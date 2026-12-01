using System;
using System.Collections.Generic;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Threading;
using HPPH;
using RGB.NET.Core;
using AvaloniaColor = Avalonia.Media.Color;
using Point = RGB.NET.Core.Point;
using Rectangle = RGB.NET.Core.Rectangle;
using Size = RGB.NET.Core.Size;

namespace RGB.NET.Samples.Playground;

/// <summary>
/// Represents a control drawing the LEDs of all devices of a surface with the colors last sent to the devices.
/// Devices can be selected and dragged.
/// </summary>
internal sealed class SurfacePreview : Control
{
    #region Constants

    private const double MARGIN = 16;

    private static readonly IBrush BACKGROUND = new ImmutableSolidColorBrush(AvaloniaColor.FromRgb(16, 16, 16));
    private static readonly IBrush DEVICE_BACKGROUND = new ImmutableSolidColorBrush(AvaloniaColor.FromRgb(32, 32, 32));
    private static readonly IBrush DEVICE_OUTLINE = new ImmutableSolidColorBrush(Colors.DimGray);
    private static readonly IBrush SELECTED_OUTLINE = new ImmutableSolidColorBrush(Colors.DodgerBlue);
    private static readonly IBrush DISCONNECTED_OUTLINE = new ImmutableSolidColorBrush(Colors.OrangeRed);

    #endregion

    #region Properties & Fields

    private readonly RGBSurface _surface;
    private readonly Dictionary<IRGBDevice, DeviceFrame> _frames = [];
    private readonly Action _redraw;
    private int _isRedrawPending;

    private View? _dragView;
    private IRGBDevice? _dragDevice;
    private Point _dragOffset;

    /// <summary>
    /// Gets or sets the selected device.
    /// </summary>
    public IRGBDevice? SelectedDevice
    {
        get;
        set
        {
            if (field == value) return;

            field = value;
            SelectionChanged?.Invoke(value);
            InvalidateVisual();
        }
    }

    #endregion

    #region Events

    /// <summary>
    /// Occurs when the selected device changed.
    /// </summary>
    public event Action<IRGBDevice?>? SelectionChanged;

    #endregion

    #region Constructors

    /// <param name="surface">The surface to show. Its structural events have to arrive on the UI thread.</param>
    public SurfacePreview(RGBSurface surface)
    {
        this._surface = surface;

        _redraw = Redraw;
        ClipToBounds = true;
        Focusable = true;

        surface.DevicesChanged += OnDevicesChanged;
        surface.LayoutChanged += (_, _) => RequestRedraw();
    }

    #endregion

    #region Methods

    private void OnDevicesChanged(object? sender, DevicesChangedEventArgs e)
    {
        foreach (IRGBDevice device in e.Removed)
        {
            if (_frames.Remove(device, out DeviceFrame? frame))
                frame.Dispose();

            if (SelectedDevice == device)
                SelectedDevice = null;
        }

        foreach (IRGBDevice device in e.Added)
            _frames.TryAdd(device, new DeviceFrame(device, RequestRedraw));

        RequestRedraw();
    }

    // called on the update thread with every commit, so only one redraw is queued at a time
    private void RequestRedraw()
    {
        if (Interlocked.Exchange(ref _isRedrawPending, 1) == 0)
            Dispatcher.UIThread.Post(_redraw, DispatcherPriority.Render);
    }

    private void Redraw()
    {
        Volatile.Write(ref _isRedrawPending, 0);
        InvalidateVisual();
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        context.FillRectangle(BACKGROUND, new Rect(Bounds.Size));

        // while dragging the view stays as it is, otherwise it would follow the growing surface
        if ((_dragView ?? CreateView()) is not { } view) return;

        foreach ((IRGBDevice device, DeviceFrame frame) in _frames)
            if (device != SelectedDevice)
                frame.Render(context, view, false);

        // the selected device is drawn last, so it's on top
        if ((SelectedDevice != null) && _frames.TryGetValue(SelectedDevice, out DeviceFrame? selected))
            selected.Render(context, view, true);
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (CreateView() is not { } view) return;

        Point location = view.ToSurface(e.GetPosition(this));
        IRGBDevice? device = HitTest(location);
        SelectedDevice = device;
        if (device == null) return;

        _dragView = view;
        _dragDevice = device;
        _dragOffset = location - device.Location;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if ((_dragView is not { } view) || (_dragDevice == null)) return;

        _dragDevice.Location = view.ToSurface(e.GetPosition(this)) - _dragOffset;
        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        EndDrag();
        e.Pointer.Capture(null);
    }

    /// <inheritdoc />
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        EndDrag();
    }

    private void EndDrag()
    {
        if (_dragView == null) return;

        _dragView = null;
        _dragDevice = null;
        InvalidateVisual();
    }

    // the selected device first, since it's drawn on top
    private IRGBDevice? HitTest(Point location)
    {
        if ((SelectedDevice != null) && Contains(SelectedDevice.Boundary, location)) return SelectedDevice;

        IRGBDevice? hit = null;
        foreach (IRGBDevice device in _frames.Keys)
            if (Contains(device.Boundary, location))
                hit = device;

        return hit;
    }

    private static bool Contains(Rectangle rectangle, Point point)
        => (point.X >= rectangle.Location.X) && (point.Y >= rectangle.Location.Y)
        && (point.X <= (rectangle.Location.X + rectangle.Size.Width)) && (point.Y <= (rectangle.Location.Y + rectangle.Size.Height));

    private View? CreateView()
    {
        Rectangle boundary = _surface.Boundary;
        if (boundary.IsEmpty) return null;

        double scale = Math.Min((Bounds.Width - (2 * MARGIN)) / boundary.Size.Width, (Bounds.Height - (2 * MARGIN)) / boundary.Size.Height);
        if (scale <= 0) return null;

        // centered in the control
        double offsetX = ((Bounds.Width - (boundary.Size.Width * scale)) / 2) - (boundary.Location.X * scale);
        double offsetY = ((Bounds.Height - (boundary.Size.Height * scale)) / 2) - (boundary.Location.Y * scale);
        return new View(scale, offsetX, offsetY);
    }

    #endregion

    /// <summary>
    /// Represents the mapping from surface coordinates to the control.
    /// </summary>
    private readonly record struct View(double Scale, double OffsetX, double OffsetY)
    {
        public Matrix Matrix => Matrix.CreateScale(Scale, Scale) * Matrix.CreateTranslation(OffsetX, OffsetY);

        public Point ToSurface(Avalonia.Point point) => new((float)((point.X - OffsetX) / Scale), (float)((point.Y - OffsetY) / Scale));
    }

    /// <summary>
    /// Keeps a copy of the last committed frame of a device, since the committed buffers are only valid during the event.
    /// </summary>
    private sealed class DeviceFrame : IDisposable
    {
        #region Properties & Fields

        private readonly Lock _lock = new();
        private readonly IRGBDevice _device;
        private readonly Action _committed;
        private LedCollection _leds = LedCollection.Empty;
        private ColorBGRA[] _colors = [];

        #endregion

        #region Constructors

        public DeviceFrame(IRGBDevice device, Action committed)
        {
            this._device = device;
            this._committed = committed;

            device.FrameCommitted += OnFrameCommitted;
        }

        #endregion

        #region Methods

        private void OnFrameCommitted(IRGBDevice sender, DeviceFrameCommittedEventArgs args)
        {
            lock (_lock)
            {
                if (_colors.Length != args.Output.Length)
                    _colors = new ColorBGRA[args.Output.Length];

                _leds = args.Leds;
                args.Output.ToColorBGRA(_colors);
            }

            _committed();
        }

        public void Render(DrawingContext context, View view, bool isSelected)
        {
            Matrix transform = GetDeviceTransform() * view.Matrix;
            double unit = 1 / (view.Scale * Math.Max(_device.Scale.Horizontal, _device.Scale.Vertical));

            // a disconnected device still gets its frames, so it's up to date once it returns
            bool isConnected = _device.ConnectionState == DeviceConnectionState.Connected;
            IBrush outline = !isConnected ? DISCONNECTED_OUTLINE : isSelected ? SELECTED_OUTLINE : DEVICE_OUTLINE;

            using (context.PushTransform(transform))
            using (context.PushOpacity(isConnected ? 1 : 0.3))
            {
                context.DrawRectangle(DEVICE_BACKGROUND, new Pen(outline, (isSelected ? 3 : 1.5) * unit), new Rect(0, 0, _device.Size.Width, _device.Size.Height));

                lock (_lock)
                {
                    // before the first frame the LEDs are drawn black
                    LedCollection leds = _leds.Count > 0 ? _leds : _device.Leds;
                    for (int i = 0; i < leds.Count; i++)
                    {
                        Led led = leds[i];
                        ColorBGRA color = i < _colors.Length ? _colors[i] : default;
                        ImmutableSolidColorBrush brush = new(AvaloniaColor.FromRgb(color.R, color.G, color.B));
                        Rect rect = new Rect(led.Location.X, led.Location.Y, led.Size.Width, led.Size.Height).Deflate(Math.Min(led.Size.Width, led.Size.Height) * 0.08);

                        if (led.Shape == Shape.Circle)
                            context.DrawEllipse(brush, null, rect);
                        else
                            context.FillRectangle(brush, rect);
                    }
                }
            }
        }

        // the same placement the LEDs get: scaled, rotated around the center of the scaled device and moved so the rotated device starts at its location
        private Matrix GetDeviceTransform()
        {
            Size actualSize = _device.ActualSize;
            Size rotatedSize = _device.Boundary.Size;
            Point location = _device.Location;

            return Matrix.CreateScale(_device.Scale.Horizontal, _device.Scale.Vertical)
                 * Matrix.CreateTranslation(-actualSize.Width / 2, -actualSize.Height / 2)
                 * Matrix.CreateRotation(_device.Rotation.Radians)
                 * Matrix.CreateTranslation((rotatedSize.Width / 2) + location.X, (rotatedSize.Height / 2) + location.Y);
        }

        public void Dispose() => _device.FrameCommitted -= OnFrameCommitted;

        #endregion
    }
}
