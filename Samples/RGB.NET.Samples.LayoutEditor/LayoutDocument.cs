using System;
using System.Collections.Generic;
using System.Linq;
using RGB.NET.Core;
using RGB.NET.Layout;

namespace RGB.NET.Samples.LayoutEditor;

/// <summary>
/// Represents the edited layout. The panels change it directly and call <see cref="NotifyChanged"/> afterwards.
/// </summary>
internal sealed class LayoutDocument
{
    #region Properties & Fields

    public string? Name { get; set; }
    public string? Description { get; set; }
    public string? Author { get; set; }
    public string? Vendor { get; set; }
    public string? Model { get; set; }
    public RGBDeviceType Type { get; set; } = RGBDeviceType.Unknown;
    public Shape Shape { get; set; } = Shape.Rectangle;
    public float Width { get; set; }
    public float Height { get; set; }
    public float LedUnitWidth { get; set; } = 19.05f;
    public float LedUnitHeight { get; set; } = 19.05f;
    public object? CustomData { get; init; }

    /// <summary>
    /// Gets the loaded layout. The editor does not change its images, variants and other model names, they are saved as loaded.
    /// </summary>
    public DeviceLayout Loaded { get; init; } = new();

    /// <summary>
    /// Gets the LEDs in the order they are saved.
    /// </summary>
    public List<EditableLed> Leds { get; } = [];

    /// <summary>
    /// Gets the file the layout was loaded from or saved to. <c>null</c> for a new layout.
    /// </summary>
    public string? Path { get; init; }

    public bool IsDirty { get; private set; }

    #endregion

    #region Events

    /// <summary>
    /// Occurs when the layout changed. The argument is the control that changed it, so it can skip refreshing itself.
    /// </summary>
    public event Action<object?>? Changed;

    #endregion

    #region Methods

    public static LayoutDocument CreateNew()
        => new()
        {
            Name = "New layout",
            Width = 100,
            Height = 50
        };

    public static LayoutDocument FromLayout(DeviceLayout layout, string path)
    {
        LayoutDocument document = new()
        {
            Name = layout.Name,
            Description = layout.Description,
            Author = layout.Author,
            Vendor = layout.Vendor,
            Model = layout.Model,
            Type = layout.Type,
            Shape = layout.Shape,
            Width = layout.Width,
            Height = layout.Height,
            LedUnitWidth = layout.Unit.Width,
            LedUnitHeight = layout.Unit.Height,
            CustomData = layout.CustomData,
            Loaded = layout,
            Path = path
        };
        document.Leds.AddRange(layout.Leds.Select(EditableLed.FromLayout));
        return document;
    }

    public DeviceLayout ToLayout()
        => new()
        {
            Name = Name,
            Description = Description,
            Author = Author,
            Vendor = Vendor,
            Model = Model,
            Type = Type,
            Shape = Shape,
            Width = Width,
            Height = Height,
            ShapeData = Shape == Shape.Custom ? Loaded.ShapeData : null,
            Unit = new Size(LedUnitWidth, LedUnitHeight),
            Models = Loaded.Models,
            Image = Loaded.Image,
            Images = Loaded.Images,
            Variants = Loaded.Variants,
            CustomData = CustomData,
            Leds = [.. Leds.Select(led => led.ToLayout())]
        };

    public void NotifyChanged(object? source)
    {
        IsDirty = true;
        Changed?.Invoke(source);
    }

    /// <summary>
    /// Gets what is wrong with the LEDs: ids that name no <see cref="LedId"/> are skipped when the layout is applied,
    /// and a LED listed twice only gets the placement of its last entry.
    /// </summary>
    public Dictionary<EditableLed, string> GetProblems()
    {
        Dictionary<EditableLed, string> problems = [];
        Dictionary<LedId, EditableLed> used = [];
        foreach (EditableLed led in Leds)
        {
            if (!LedIds.TryGet(led.Id, out LedId id))
                problems[led] = "The id names no LedId, the LED is skipped when the layout is applied.";
            else if (used.TryGetValue(id, out EditableLed? first))
                problems[led] = problems[first] = $"{id} is listed twice, only the last entry is used.";
            else if ((led.Shape == Shape.Custom) && (LedShapes.Get(led.ShapeData) == null))
                problems[led] = "The shape data is not a valid path.";
            else if ((led.Width <= 0) || (led.Height <= 0))
                problems[led] = "The LED has no size.";

            used.TryAdd(id, led);
        }

        return problems;
    }

    /// <summary>
    /// Sets the size of the device to the LEDs, with the same margin on the right and bottom as on the left and top.
    /// </summary>
    public void FitSizeToLeds()
    {
        if (Leds.Count == 0) return;

        float left = Leds.Min(led => led.X);
        float top = Leds.Min(led => led.Y);
        float right = Leds.Max(led => led.X + led.Width);
        float bottom = Leds.Max(led => led.Y + led.Height);

        Width = right + Math.Max(0, left);
        Height = bottom + Math.Max(0, top);
    }

    /// <summary>
    /// Adds a LED after the specified one: the next free id, placed to its right with the same size and shape.
    /// </summary>
    public EditableLed AddLed(EditableLed? after)
    {
        HashSet<LedId> used = [];
        foreach (EditableLed led in Leds)
            if (LedIds.TryGet(led.Id, out LedId id))
                used.Add(id);

        EditableLed? previous = after ?? Leds.LastOrDefault();
        LedId? previousId = (previous != null) && LedIds.TryGet(previous.Id, out LedId parsed) ? parsed : null;

        EditableLed added = previous == null
                                ? new EditableLed { Width = LedUnitWidth, Height = LedUnitHeight }
                                : new EditableLed
                                {
                                    X = previous.X + previous.Width,
                                    Y = previous.Y,
                                    Width = previous.Width,
                                    Height = previous.Height,
                                    Shape = previous.Shape,
                                    ShapeData = previous.ShapeData
                                };
        added.Id = LedIds.Next(previousId, used).ToString();

        int index = previous == null ? Leds.Count : Leds.IndexOf(previous) + 1;
        Leds.Insert(index, added);
        return added;
    }

    public void Move(EditableLed led, int offset)
    {
        int index = Leds.IndexOf(led);
        int target = index + offset;
        if ((index < 0) || (target < 0) || (target >= Leds.Count)) return;

        Leds.RemoveAt(index);
        Leds.Insert(target, led);
    }

    #endregion
}
