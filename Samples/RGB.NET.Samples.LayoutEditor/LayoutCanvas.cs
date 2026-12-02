using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using RGB.NET.Core;
using AvaloniaColor = Avalonia.Media.Color;
using Point = Avalonia.Point;

namespace RGB.NET.Samples.LayoutEditor;

/// <summary>
/// Represents a control drawing the device and its LEDs in mm. LEDs can be selected, dragged and moved with the arrow keys.
/// </summary>
internal sealed class LayoutCanvas : Control
{
    #region Constants

    private const double MARGIN = 24;
    private const float GRID = 10;
    private const float SNAP = 0.5f;
    private const float SNAP_FINE = 0.01f;

    private static readonly IBrush BACKGROUND = new ImmutableSolidColorBrush(AvaloniaColor.FromRgb(16, 16, 16));
    private static readonly IBrush DEVICE_BACKGROUND = new ImmutableSolidColorBrush(AvaloniaColor.FromRgb(36, 36, 36));
    private static readonly IBrush DEVICE_OUTLINE = new ImmutableSolidColorBrush(Colors.DimGray);
    private static readonly IBrush GRID_LINE = new ImmutableSolidColorBrush(AvaloniaColor.FromRgb(44, 44, 44));
    private static readonly IBrush LED_FILL = new ImmutableSolidColorBrush(AvaloniaColor.FromArgb(90, 120, 160, 200));
    private static readonly IBrush LED_OUTLINE = new ImmutableSolidColorBrush(AvaloniaColor.FromRgb(120, 160, 200));
    private static readonly IBrush SELECTED_FILL = new ImmutableSolidColorBrush(AvaloniaColor.FromArgb(140, 30, 144, 255));
    private static readonly IBrush SELECTED_OUTLINE = new ImmutableSolidColorBrush(Colors.DodgerBlue);
    private static readonly IBrush PROBLEM_OUTLINE = new ImmutableSolidColorBrush(Colors.OrangeRed);
    private static readonly IBrush LABEL = new ImmutableSolidColorBrush(Colors.White);
    private static readonly Typeface LABEL_FONT = new(FontFamily.Default);

    #endregion

    #region Properties & Fields

    private LayoutDocument _document = LayoutDocument.CreateNew();
    private View? _dragView;
    private float _dragOffsetX;
    private float _dragOffsetY;

    public LayoutDocument Document
    {
        get => _document;
        set
        {
            _document.Changed -= OnDocumentChanged;
            _document = value;
            _document.Changed += OnDocumentChanged;

            SelectedLed = null;
            InvalidateVisual();
        }
    }

    public EditableLed? SelectedLed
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

    public event Action<EditableLed?>? SelectionChanged;

    #endregion

    #region Constructors

    public LayoutCanvas()
    {
        Focusable = true;
        ClipToBounds = true;
    }

    #endregion

    #region Methods

    private void OnDocumentChanged(object? source) => InvalidateVisual();

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        context.FillRectangle(BACKGROUND, new Rect(Bounds.Size));

        View? view = _dragView ?? CreateView();
        if (view == null) return;

        View v = view.Value;
        Dictionary<EditableLed, string> problems = _document.GetProblems();

        using (context.PushTransform(v.Matrix))
        {
            Rect device = new(0, 0, Math.Max(0, _document.Width), Math.Max(0, _document.Height));
            Pen deviceOutline = new(DEVICE_OUTLINE, 1.5 / v.Scale);
            if (_document.Shape == Shape.Circle)
                context.DrawEllipse(DEVICE_BACKGROUND, deviceOutline, device);
            else
                context.DrawRectangle(DEVICE_BACKGROUND, deviceOutline, device);

            DrawGrid(context, v);

            // the selected LED last, so it's on top
            foreach (EditableLed led in _document.Leds)
                if (led != SelectedLed)
                    DrawLed(context, v, led, false, problems.ContainsKey(led));

            if (SelectedLed != null)
                DrawLed(context, v, SelectedLed, true, problems.ContainsKey(SelectedLed));
        }

        // labels are drawn unscaled, so they stay readable
        foreach (EditableLed led in _document.Leds)
            DrawLabel(context, v, led);
    }

    private static void DrawGrid(DrawingContext context, View view)
    {
        Rect content = view.Content;
        Pen pen = new(GRID_LINE, 1 / view.Scale);

        for (double x = Math.Ceiling(content.Left / GRID) * GRID; x <= content.Right; x += GRID)
            context.DrawLine(pen, new Point(x, content.Top), new Point(x, content.Bottom));

        for (double y = Math.Ceiling(content.Top / GRID) * GRID; y <= content.Bottom; y += GRID)
            context.DrawLine(pen, new Point(content.Left, y), new Point(content.Right, y));
    }

    private static void DrawLed(DrawingContext context, View view, EditableLed led, bool isSelected, bool hasProblem)
    {
        Rect rect = new(led.X, led.Y, Math.Max(0, led.Width), Math.Max(0, led.Height));
        IBrush fill = isSelected ? SELECTED_FILL : LED_FILL;
        Pen outline = new(hasProblem ? PROBLEM_OUTLINE : isSelected ? SELECTED_OUTLINE : LED_OUTLINE, (isSelected || hasProblem ? 2.5 : 1) / view.Scale);

        switch (led.Shape)
        {
            case Shape.Circle:
                context.DrawEllipse(fill, outline, rect);
                break;

            case Shape.Custom when LedShapes.Get(led.ShapeData) is { } shape:
                // the path is in 0..1, so it's stretched to the LED
                Geometry geometry = shape.Clone();
                geometry.Transform = new MatrixTransform(Matrix.CreateScale(rect.Width, rect.Height) * Matrix.CreateTranslation(rect.X, rect.Y));
                context.DrawGeometry(fill, outline, geometry);
                break;

            default:
                context.DrawRectangle(fill, outline, rect);
                break;
        }
    }

    private static void DrawLabel(DrawingContext context, View view, EditableLed led)
    {
        Rect rect = new Rect(led.X, led.Y, led.Width, led.Height).TransformToAABB(view.Matrix);
        if ((rect.Width < 12) || (rect.Height < 10)) return;

        // the device type is already clear from the layout, so only the rest of the name is shown
        int separator = led.Id.IndexOf('_', StringComparison.Ordinal);
        string text = separator >= 0 ? led.Id[(separator + 1)..] : led.Id;

        double fontSize = Math.Min(12, rect.Height * 0.4);
        FormattedText label = CreateLabel(text, fontSize);
        if (label.Width > (rect.Width - 4))
        {
            // shrunk to fit, but not until it's unreadable
            fontSize *= (rect.Width - 4) / label.Width;
            if (fontSize < 6) return;

            label = CreateLabel(text, fontSize);
        }

        context.DrawText(label, new Point(rect.Center.X - (label.Width / 2), rect.Center.Y - (label.Height / 2)));
    }

    private static FormattedText CreateLabel(string text, double fontSize)
        => new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, LABEL_FONT, fontSize, LABEL);

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();

        if (CreateView() is not { } view) return;

        (float x, float y) = view.ToLayout(e.GetPosition(this));
        EditableLed? led = HitTest(x, y);
        SelectedLed = led;
        if (led == null) return;

        // the view is frozen while dragging, so a LED dragged outside the device doesn't rescale everything
        _dragView = view;
        _dragOffsetX = x - led.X;
        _dragOffsetY = y - led.Y;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if ((_dragView is not { } view) || (SelectedLed is not { } led)) return;

        float snap = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? SNAP_FINE : SNAP;
        (float x, float y) = view.ToLayout(e.GetPosition(this));
        MoveTo(led, Snap(x - _dragOffsetX, snap), Snap(y - _dragOffsetY, snap));
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragView == null) return;

        e.Pointer.Capture(null);
        EndDrag();
    }

    /// <inheritdoc />
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        EndDrag();
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (SelectedLed is not { } led) return;

        float step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 5 : SNAP;
        switch (e.Key)
        {
            case Key.Left: MoveTo(led, led.X - step, led.Y); break;
            case Key.Right: MoveTo(led, led.X + step, led.Y); break;
            case Key.Up: MoveTo(led, led.X, led.Y - step); break;
            case Key.Down: MoveTo(led, led.X, led.Y + step); break;
            default: return;
        }

        e.Handled = true;
    }

    private void MoveTo(EditableLed led, float x, float y)
    {
        if ((led.X == x) && (led.Y == y)) return;

        led.X = x;
        led.Y = y;
        _document.NotifyChanged(this);
    }

    private void EndDrag()
    {
        if (_dragView == null) return;

        _dragView = null;
        InvalidateVisual();
    }

    // the selected LED first, since it's drawn on top, then the last one drawn
    private EditableLed? HitTest(float x, float y)
    {
        if ((SelectedLed != null) && Contains(SelectedLed, x, y)) return SelectedLed;

        for (int i = _document.Leds.Count - 1; i >= 0; i--)
            if (Contains(_document.Leds[i], x, y))
                return _document.Leds[i];

        return null;
    }

    private static bool Contains(EditableLed led, float x, float y)
        => (x >= led.X) && (y >= led.Y) && (x <= (led.X + led.Width)) && (y <= (led.Y + led.Height));

    private static float Snap(float value, float step) => MathF.Round(value / step) * step;

    private View? CreateView()
    {
        // the device and every LED, even those outside of it
        Rect content = new(0, 0, Math.Max(1, _document.Width), Math.Max(1, _document.Height));
        foreach (EditableLed led in _document.Leds)
            content = content.Union(new Rect(led.X, led.Y, Math.Max(0, led.Width), Math.Max(0, led.Height)));

        double scale = Math.Min((Bounds.Width - (2 * MARGIN)) / content.Width, (Bounds.Height - (2 * MARGIN)) / content.Height);
        if (scale <= 0) return null;

        // centered in the control
        double offsetX = ((Bounds.Width - (content.Width * scale)) / 2) - (content.X * scale);
        double offsetY = ((Bounds.Height - (content.Height * scale)) / 2) - (content.Y * scale);
        return new View(scale, offsetX, offsetY, content);
    }

    #endregion

    /// <summary>
    /// Represents the mapping from the layout in mm to the control.
    /// </summary>
    private readonly record struct View(double Scale, double OffsetX, double OffsetY, Rect Content)
    {
        public Matrix Matrix => Matrix.CreateScale(Scale, Scale) * Matrix.CreateTranslation(OffsetX, OffsetY);

        public (float X, float Y) ToLayout(Point point) => ((float)((point.X - OffsetX) / Scale), (float)((point.Y - OffsetY) / Scale));
    }
}
