using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <inheritdoc />
/// <summary>
/// Represents the renderer drawing the <see cref="LedGroup"/> attached to a surface.
/// </summary>
/// <remarks>
/// There is one per surface, created when the first group is attached.
/// The groups are drawn in ascending <see cref="LedGroup.ZIndex"/>.
/// The targets of a group and their rectangles normalized to the area are cached until its LEDs, the layout of the surface or the <see cref="IBrush.Mode"/> changed, so a frame that changes nothing does not allocate.
/// </remarks>
public sealed class LedGroupRenderer : ISurfaceRenderer
{
    #region Properties & Fields

    private readonly Lock _lock = new();
    private ImmutableArray<GroupEntry> _entries = [];
    private Color[] _results = [];

    /// <inheritdoc />
    public int Order => 0;

    #endregion

    #region Constructors

    internal LedGroupRenderer() { }

    #endregion

    #region Methods

    internal void Add(LedGroup group)
    {
        lock (_lock)
            _entries = _entries.Add(new GroupEntry(group));
    }

    internal void Remove(LedGroup group)
    {
        lock (_lock)
            for (int i = 0; i < _entries.Length; i++)
                if (_entries[i].Group == group)
                {
                    _entries = _entries.RemoveAt(i);
                    return;
                }
    }

    /// <inheritdoc />
    /// <remarks>
    /// A group that throws does not stop the others. After all groups are drawn, a <see cref="LedGroupRenderException"/> naming the first failed group and its brush is thrown.
    /// </remarks>
    public void Render(in FrameContext context)
    {
        long layoutVersion = context.Surface.LayoutVersion;

        (LedGroup group, IBrush brush, Exception exception)? failure = null;
        int failedGroups = 0;
        foreach (GroupEntry entry in GetSortedEntries())
        {
            LedGroup group = entry.Group;
            if (!group.IsEnabled) continue;

            IBrush? brush = group.Brush;
            if ((brush == null) || !brush.IsEnabled) continue;

            try
            {
                Render(context, entry, brush, layoutVersion);
            }
            catch (Exception ex)
            {
                failure ??= (group, brush, ex);
                failedGroups++;
            }
        }

        if (failure is (LedGroup failedGroup, IBrush failedBrush, Exception exception))
            throw new LedGroupRenderException(failedGroup, failedBrush, failedGroups, exception);
    }

    private void Render(in FrameContext context, GroupEntry entry, IBrush brush, long layoutVersion)
    {
        LedGroup group = entry.Group;

        entry.Update(context.Surface, group.Leds, layoutVersion, brush.Mode);

        brush.Advance(context.Time);

        int count = entry.Targets.Length;
        if (count == 0) return;

        if (_results.Length < count)
            _results = new Color[count];

        Span<Color> results = _results.AsSpan(0, count);
        brush.Render(new BrushContext(entry.Area, context.Time, entry.NormalizedRectangles), entry.Targets, results);

        float opacity = group.Opacity;
        if (opacity < 1)
            results.MultiplyAlpha(Math.Max(opacity, 0));

        BlendMode blendMode = group.BlendMode;
        foreach (DeviceRun run in entry.Runs)
        {
            Span<Color> colors = context.GetColors(run.Device, out LedCollection leds);

            // The LEDs of the device were reconfigured after the targets were cached
            if (leds != run.Leds)
            {
                entry.Invalidate();
                continue;
            }

            Span<Color> source = results.Slice(run.Start, run.Count);
            if (run.FirstSlot >= 0)
                ColorBlend.Apply(blendMode, colors.Slice(run.FirstSlot, run.Count), source);
            else
                ColorBlend.Apply(blendMode, colors, entry.Slots.AsSpan(run.Start, run.Count), source);
        }
    }

    private ImmutableArray<GroupEntry> GetSortedEntries()
    {
        ImmutableArray<GroupEntry> entries = _entries;
        if (IsSorted(entries.AsSpan())) return entries;

        lock (_lock)
        {
            // OrderBy is stable, so equal z-indices stay in the order they were attached
            if (!IsSorted(_entries.AsSpan()))
                _entries = [.. _entries.OrderBy(x => x.Group.ZIndex)];

            return _entries;
        }
    }

    private static bool IsSorted(ReadOnlySpan<GroupEntry> entries)
    {
        for (int i = 1; i < entries.Length; i++)
            if (entries[i - 1].Group.ZIndex > entries[i].Group.ZIndex)
                return false;

        return true;
    }

    #endregion

    // FirstSlot is -1 if the slots of the run are not in order without gaps
    private readonly record struct DeviceRun(IRGBDevice Device, LedCollection Leds, int Start, int Count, int FirstSlot);

    /// <summary>
    /// A group and its cached targets.
    /// </summary>
    /// <remarks>
    /// The cache is only used on the frame thread.
    /// </remarks>
    private sealed class GroupEntry(LedGroup group)
    {
        #region Properties & Fields

        private ImmutableArray<Led> _leds;
        private long _layoutVersion;
        private RenderMode _mode;
        private bool _isValid;

        public LedGroup Group { get; } = group;

        public RenderTarget[] Targets { get; private set; } = [];
        public Rectangle[] NormalizedRectangles { get; private set; } = [];
        public int[] Slots { get; private set; } = [];
        public DeviceRun[] Runs { get; private set; } = [];
        public Rectangle Area { get; private set; }

        #endregion

        #region Methods

        public void Invalidate() => _isValid = false;

        public void Update(RGBSurface surface, ImmutableArray<Led> leds, long layoutVersion, RenderMode mode)
        {
            if (_isValid && (_layoutVersion == layoutVersion) && (_mode == mode) && (_leds == leds)) return;

            _leds = leds;
            _layoutVersion = layoutVersion;
            _mode = mode;
            _isValid = true;

            Rebuild(surface);
        }

        private void Rebuild(RGBSurface surface)
        {
            List<(IRGBDevice device, LedCollection leds, List<(Led led, int slot)> targets)> devices = [];
            Dictionary<IRGBDevice, int> deviceIndices = [];
            int count = 0;
            foreach (Led led in _leds)
            {
                IRGBDevice device = led.Device;
                if (device.Surface != surface) continue;

                if (!deviceIndices.TryGetValue(device, out int deviceIndex))
                {
                    deviceIndex = devices.Count;
                    deviceIndices.Add(device, deviceIndex);
                    devices.Add((device, device.Leds, []));
                }

                (_, LedCollection deviceLeds, List<(Led led, int slot)> deviceTargets) = devices[deviceIndex];
                int slot = led.Index;
                if (((uint)slot >= (uint)deviceLeds.Count) || (deviceLeds[slot] != led)) continue;

                deviceTargets.Add((led, slot));
                count++;
            }

            RenderTarget[] targets = new RenderTarget[count];
            Rectangle[] normalizedRectangles = new Rectangle[count];
            int[] slots = new int[count];
            List<DeviceRun> runs = [];

            Rectangle bounds = count == 0 ? new Rectangle() : new Rectangle(devices.SelectMany(x => x.targets).Select(x => x.led.AbsoluteBoundary));
            Point offset = _mode == RenderMode.Relative ? new Point(-bounds.Location.X, -bounds.Location.Y) : new Point();
            Rectangle area = _mode == RenderMode.Relative ? new Rectangle(bounds.Size) : surface.Boundary;

            int index = 0;
            foreach ((IRGBDevice device, LedCollection deviceLeds, List<(Led led, int slot)> deviceTargets) in devices)
            {
                if (deviceTargets.Count == 0) continue;

                int firstSlot = deviceTargets[0].slot;
                for (int i = 1; i < deviceTargets.Count; i++)
                    if (deviceTargets[i].slot != (firstSlot + i))
                    {
                        firstSlot = -1;
                        break;
                    }

                runs.Add(new DeviceRun(device, deviceLeds, index, deviceTargets.Count, firstSlot));
                foreach ((Led led, int slot) in deviceTargets)
                {
                    Rectangle rectangle = led.AbsoluteBoundary.Translate(offset);
                    targets[index] = new RenderTarget(led, rectangle);
                    normalizedRectangles[index] = rectangle.NormalizeTo(area);
                    slots[index] = slot;
                    index++;
                }
            }

            Area = area;
            Targets = targets;
            NormalizedRectangles = normalizedRectangles;
            Slots = slots;
            Runs = [.. runs];
        }

        #endregion
    }
}
