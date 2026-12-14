using System;
using System.Collections.Immutable;
using RGB.NET.Core;

namespace RGB.NET.Layout.WebEditor.Editing;

/// <summary>
/// Represents what a drag in the view does.
/// </summary>
public enum DragKind
{
    /// <summary>
    /// Moves the selected LEDs.
    /// </summary>
    Move,

    /// <summary>
    /// Resizes the selected LED.
    /// </summary>
    Resize,

    /// <summary>
    /// Selects the LEDs inside a box.
    /// </summary>
    Box,

    /// <summary>
    /// Measures the distance between two points.
    /// </summary>
    Measure
}

/// <summary>
/// Represents the side or corner a LED is resized at.
/// </summary>
[Flags]
public enum ResizeHandle
{
    /// <summary>
    /// No side.
    /// </summary>
    None = 0,

    /// <summary>
    /// The top.
    /// </summary>
    Top = 1,

    /// <summary>
    /// The right.
    /// </summary>
    Right = 2,

    /// <summary>
    /// The bottom.
    /// </summary>
    Bottom = 4,

    /// <summary>
    /// The left.
    /// </summary>
    Left = 8
}

/// <summary>
/// Represents a drag in the view: where it started, where it is and what that does. Nothing is changed before it ends.
/// </summary>
public sealed class LayoutDrag
{
    #region Properties & Fields

    private readonly double _startX;
    private readonly double _startY;
    private readonly Size _unit;
    private readonly SnapMode _mode;
    private readonly LedLayout? _anchor;

    /// <summary>
    /// Gets what the drag does.
    /// </summary>
    public DragKind Kind { get; }

    /// <summary>
    /// Gets the moved or resized LEDs as they were before the drag.
    /// </summary>
    public ImmutableArray<LedLayout> Leds { get; }

    /// <summary>
    /// Gets the side or corner a LED is resized at.
    /// </summary>
    public ResizeHandle Handle { get; }

    /// <summary>
    /// Gets a value indicating whether a box selection adds to the selection.
    /// </summary>
    public bool IsAdding { get; }

    /// <summary>
    /// Gets the horizontal distance the LEDs are moved by in mm.
    /// </summary>
    public double OffsetX { get; private set; }

    /// <summary>
    /// Gets the vertical distance the LEDs are moved by in mm.
    /// </summary>
    public double OffsetY { get; private set; }

    /// <summary>
    /// Gets the area of the resized LED or of the box in mm.
    /// </summary>
    public Rectangle Bounds { get; private set; }

    /// <summary>
    /// Gets the horizontal position the drag started at in mm.
    /// </summary>
    public double StartX => _startX;

    /// <summary>
    /// Gets the vertical position the drag started at in mm.
    /// </summary>
    public double StartY => _startY;

    /// <summary>
    /// Gets the horizontal position the drag is at in mm, without the grid.
    /// </summary>
    public double EndX { get; private set; }

    /// <summary>
    /// Gets the vertical position the drag is at in mm, without the grid.
    /// </summary>
    public double EndY { get; private set; }

    /// <summary>
    /// Gets the distance between the start and the end of the drag in mm.
    /// </summary>
    public double Distance => Math.Sqrt(((EndX - _startX) * (EndX - _startX)) + ((EndY - _startY) * (EndY - _startY)));

    /// <summary>
    /// Gets a value indicating whether the drag changes something.
    /// </summary>
    public bool HasChange => Kind switch
    {
        DragKind.Move => (OffsetX != 0) || (OffsetY != 0),
        DragKind.Resize => Bounds != GetBounds(_anchor!),
        _ => true
    };

    #endregion

    #region Constructors

    private LayoutDrag(DragKind kind, ImmutableArray<LedLayout> leds, LedLayout? anchor, ResizeHandle handle, bool isAdding, double x, double y, Size unit, SnapMode mode)
    {
        Kind = kind;
        Leds = leds;
        Handle = handle;
        IsAdding = isAdding;
        _anchor = anchor;
        _startX = x;
        _startY = y;
        _unit = unit;
        _mode = mode;
        EndX = x;
        EndY = y;

        Bounds = anchor == null ? new Rectangle((float)x, (float)y, 0, 0) : GetBounds(anchor);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Starts moving LEDs.
    /// </summary>
    /// <param name="leds">The LEDs.</param>
    /// <param name="anchor">The LED that is dragged, it is put on the grid and the others are moved by the same distance.</param>
    /// <param name="x">The horizontal position the drag starts at in mm.</param>
    /// <param name="y">The vertical position the drag starts at in mm.</param>
    /// <param name="unit">The unit of the layout.</param>
    /// <param name="mode">The grid.</param>
    /// <returns>The drag.</returns>
    public static LayoutDrag Move(ImmutableArray<LedLayout> leds, LedLayout anchor, double x, double y, Size unit, SnapMode mode)
    {
        ArgumentNullException.ThrowIfNull(anchor);

        return new LayoutDrag(DragKind.Move, leds, anchor, ResizeHandle.None, false, x, y, unit, mode);
    }

    /// <summary>
    /// Starts resizing a LED.
    /// </summary>
    /// <param name="led">The LED.</param>
    /// <param name="handle">The side or corner that is dragged.</param>
    /// <param name="x">The horizontal position the drag starts at in mm.</param>
    /// <param name="y">The vertical position the drag starts at in mm.</param>
    /// <param name="unit">The unit of the layout.</param>
    /// <param name="mode">The grid.</param>
    /// <returns>The drag.</returns>
    public static LayoutDrag Resize(LedLayout led, ResizeHandle handle, double x, double y, Size unit, SnapMode mode)
    {
        ArgumentNullException.ThrowIfNull(led);

        return new LayoutDrag(DragKind.Resize, [led], led, handle, false, x, y, unit, mode);
    }

    /// <summary>
    /// Starts selecting the LEDs inside a box.
    /// </summary>
    /// <param name="x">The horizontal position the drag starts at in mm.</param>
    /// <param name="y">The vertical position the drag starts at in mm.</param>
    /// <param name="isAdding"><c>true</c> to add the LEDs to the selection, <c>false</c> to select only them.</param>
    /// <returns>The drag.</returns>
    public static LayoutDrag Box(double x, double y, bool isAdding) => new(DragKind.Box, [], null, ResizeHandle.None, isAdding, x, y, default, SnapMode.Off);

    /// <summary>
    /// Starts measuring, like the distance between two keys on a photo. Nothing is changed.
    /// </summary>
    /// <param name="x">The horizontal position the drag starts at in mm.</param>
    /// <param name="y">The vertical position the drag starts at in mm.</param>
    /// <returns>The drag.</returns>
    public static LayoutDrag Measure(double x, double y) => new(DragKind.Measure, [], null, ResizeHandle.None, false, x, y, default, SnapMode.Off);

    /// <summary>
    /// Updates where the drag is.
    /// </summary>
    /// <param name="x">The horizontal position in mm.</param>
    /// <param name="y">The vertical position in mm.</param>
    /// <param name="isFree"><c>true</c> to ignore the grid, like with alt held.</param>
    public void Update(double x, double y, bool isFree)
    {
        double dx = x - _startX;
        double dy = y - _startY;
        SnapMode mode = isFree ? SnapMode.Off : _mode;
        EndX = x;
        EndY = y;

        switch (Kind)
        {
            case DragKind.Move:
                // The dragged LED lands on the grid
                OffsetX = Snapping.Snap(_anchor!.X + dx, _unit.Width, mode) - (double)_anchor.X;
                OffsetY = Snapping.Snap(_anchor.Y + dy, _unit.Height, mode) - (double)_anchor.Y;
                break;

            case DragKind.Resize:
                Bounds = Resize(_anchor!, dx, dy, mode);
                break;

            case DragKind.Box:
                Bounds = new Rectangle((float)Math.Min(_startX, x), (float)Math.Min(_startY, y), (float)Math.Abs(dx), (float)Math.Abs(dy));
                break;
        }
    }

    /// <summary>
    /// Checks if a LED is inside the box of a box selection.
    /// </summary>
    /// <param name="led">The LED.</param>
    /// <returns><c>true</c> if the LED is completely inside the box; otherwise, <c>false</c>.</returns>
    public bool IsInBox(LedLayout led)
    {
        ArgumentNullException.ThrowIfNull(led);

        Rectangle box = Bounds;
        return (led.X >= box.Location.X) && (led.Y >= box.Location.Y)
            && ((led.X + led.Width) <= (box.Location.X + box.Size.Width)) && ((led.Y + led.Height) <= (box.Location.Y + box.Size.Height));
    }

    // The size is put on the grid, the opposite side stays where it is
    private Rectangle Resize(LedLayout led, double dx, double dy, SnapMode mode)
    {
        (double x, double width) = ResizeAxis(led.X, led.Width, dx, _unit.Width, mode, Handle.HasFlag(ResizeHandle.Left), Handle.HasFlag(ResizeHandle.Right));
        (double y, double height) = ResizeAxis(led.Y, led.Height, dy, _unit.Height, mode, Handle.HasFlag(ResizeHandle.Top), Handle.HasFlag(ResizeHandle.Bottom));
        return new Rectangle((float)x, (float)y, (float)width, (float)height);
    }

    private static (double Position, double Size) ResizeAxis(float position, float size, double delta, float unit, SnapMode mode, bool isStart, bool isEnd)
    {
        if (!isStart && !isEnd) return (position, size);

        float minimum = Snapping.GetMinimumSize(unit, mode);
        float resized = Math.Max(minimum, Snapping.Snap(isStart ? size - delta : size + delta, unit, mode));
        return isStart ? (Snapping.Clean((position + (double)size) - resized, unit), resized) : (position, resized);
    }

    private static Rectangle GetBounds(LedLayout led) => new(led.X, led.Y, led.Width, led.Height);

    #endregion
}
