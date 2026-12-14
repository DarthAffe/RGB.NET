using System;
using System.Collections.Generic;
using System.Text;
using RGB.NET.Core;
using RGB.NET.Layout.Authoring.Shapes;

namespace RGB.NET.Layout.WebEditor.Editing;

/// <summary>
/// Represents a point of a <see cref="PenDrawing"/>, with the handles of a smooth point.
/// </summary>
/// <param name="Point">The point in mm.</param>
/// <param name="HandleIn">The handle the curve comes in with, <c>null</c> for a corner.</param>
/// <param name="HandleOut">The handle the curve leaves with, <c>null</c> for a corner.</param>
public readonly record struct PenNode(ShapePoint Point, ShapePoint? HandleIn = null, ShapePoint? HandleOut = null);

/// <summary>
/// Represents a shape drawn with the pen: a click adds a corner, a drag a smooth point with the drag as its handle.
/// Closed it becomes a LED with the shape, its box fitted to it, or the outline of the device.
/// </summary>
public sealed class PenDrawing
{
    #region Properties & Fields

    private readonly List<PenNode> _nodes = [];

    /// <summary>
    /// Gets the points drawn so far, in mm.
    /// </summary>
    public IReadOnlyList<PenNode> Nodes => _nodes;

    /// <summary>
    /// Gets or sets the id of the LED.
    /// </summary>
    public string Id { get; set; } = "";

    /// <summary>
    /// Gets or sets a value indicating whether the outline of the device is drawn, not a LED.
    /// </summary>
    public bool IsOutline { get; set; }

    /// <summary>
    /// Gets a value indicating whether the shape is closed, it can be added then.
    /// </summary>
    public bool IsClosed { get; private set; }

    /// <summary>
    /// Gets or sets where the pointer is in mm, the next point would go there. <c>null</c> if it is outside of the view.
    /// </summary>
    public ShapePoint? Cursor { get; set; }

    /// <summary>
    /// Gets or sets the reason the shape could not be added, <c>null</c> if there is none.
    /// </summary>
    public string? Error { get; set; }

    /// <summary>
    /// Gets a value indicating whether the shape has enough points to be closed.
    /// </summary>
    public bool CanClose => _nodes.Count >= 3;

    #endregion

    #region Methods

    /// <summary>
    /// Starts over, the id is kept.
    /// </summary>
    public void Clear()
    {
        _nodes.Clear();
        IsClosed = false;
        Error = null;
    }

    /// <summary>
    /// Checks if a position is on the first point, a click there closes the shape.
    /// </summary>
    /// <param name="x">The horizontal position in mm.</param>
    /// <param name="y">The vertical position in mm.</param>
    /// <param name="tolerance">How far off the position may be in mm, like a few px of the view.</param>
    /// <returns><c>true</c> if the shape can be closed and the position is on its first point; otherwise, <c>false</c>.</returns>
    public bool IsOnStart(double x, double y, double tolerance) => CanClose && !IsClosed && (_nodes[0].Point.DistanceTo(new ShapePoint(x, y)) <= tolerance);

    /// <summary>
    /// Adds a corner.
    /// </summary>
    /// <param name="point">The point in mm.</param>
    public void Add(ShapePoint point)
    {
        if (IsClosed) return;

        _nodes.Add(new PenNode(point));
        Error = null;
    }

    /// <summary>
    /// Makes the last point smooth, the handle it leaves with is at a position and the one it comes in with opposite of it.
    /// </summary>
    /// <param name="handle">The position of the handle in mm. On the point it is a corner again.</param>
    public void SetHandle(ShapePoint handle)
    {
        if (IsClosed || (_nodes.Count == 0)) return;

        PenNode last = _nodes[^1];
        _nodes[^1] = handle == last.Point ? new PenNode(last.Point) : new PenNode(last.Point, (2 * last.Point) - handle, handle);
    }

    /// <summary>
    /// Closes the shape.
    /// </summary>
    /// <returns><c>true</c> if the shape is closed, it needs 3 points; otherwise, <c>false</c>.</returns>
    public bool Close()
    {
        if (!CanClose) return false;

        IsClosed = true;
        return true;
    }

    /// <summary>
    /// Opens a closed shape again or removes the last point.
    /// </summary>
    public void RemoveLast()
    {
        Error = null;
        if (IsClosed)
            IsClosed = false;
        else if (_nodes.Count > 0)
            _nodes.RemoveAt(_nodes.Count - 1);
    }

    /// <summary>
    /// Gets the closed shape the points make.
    /// </summary>
    /// <returns>The shape in mm, <c>null</c> if there are less than 3 points.</returns>
    public ShapeOutline? ToOutline()
    {
        if (!CanClose) return null;

        ShapeSegment[] segments = new ShapeSegment[_nodes.Count];
        for (int i = 0; i < _nodes.Count; i++)
            segments[i] = GetSegment(_nodes[i], _nodes[(i + 1) % _nodes.Count]);

        // The last segment goes back to the first point, where the figure starts
        return new ShapeOutline([new ShapeFigure(segments)]);
    }

    /// <summary>
    /// Gets the drawn points as SVG path data in mm, open or closed, with a line to the pointer while it is open.
    /// </summary>
    /// <returns>The path data, <c>null</c> if nothing is drawn.</returns>
    public string? ToPreviewData()
    {
        if (_nodes.Count == 0) return null;

        StringBuilder builder = new();
        builder.Append(LayoutScene.Format($"M{_nodes[0].Point.X},{_nodes[0].Point.Y}"));
        for (int i = 1; i < _nodes.Count; i++)
            AppendSegment(builder, _nodes[i - 1], _nodes[i]);

        if (IsClosed)
        {
            AppendSegment(builder, _nodes[^1], _nodes[0]);
            builder.Append(" Z");
        }
        else if (Cursor is { } pointer)
            AppendSegment(builder, _nodes[^1], new PenNode(pointer));

        return builder.ToString();
    }

    /// <summary>
    /// Creates the LED of the closed shape, its box fitted to the shape.
    /// </summary>
    /// <param name="error">The reason the LED cannot be created, like a missing id; otherwise <c>null</c>.</param>
    /// <returns>The LED, <c>null</c> if it cannot be created.</returns>
    public LedLayout? CreateLed(out string? error)
    {
        string id = Id.Trim();
        error = id.Length == 0 ? "Enter the id of the LED."
              : !IsClosed ? "Close the shape first, click its first point or press Enter."
              : null;
        if (error != null) return null;

        if (ToOutline()?.FitToBounds() is not { } fit)
        {
            error = "The shape has no width or no height.";
            return null;
        }

        return new LedLayout
        {
            Id = id,
            X = (float)fit.Box.X,
            Y = (float)fit.Box.Y,
            Width = (float)fit.Box.Width,
            Height = (float)fit.Box.Height,
            Shape = Shape.Custom,
            ShapeData = fit.Path.ToString()
        };
    }

    // A curve if one of the points has a handle towards the other
    private static ShapeSegment GetSegment(PenNode from, PenNode to)
        => (from.HandleOut == null) && (to.HandleIn == null)
               ? ShapeSegment.Line(to.Point)
               : ShapeSegment.Curve(from.HandleOut ?? from.Point, to.HandleIn ?? to.Point, to.Point);

    private static void AppendSegment(StringBuilder builder, PenNode from, PenNode to)
    {
        ShapeSegment segment = GetSegment(from, to);
        builder.Append(segment.IsCurve
                           ? LayoutScene.Format($" C{segment.Control1.X},{segment.Control1.Y} {segment.Control2.X},{segment.Control2.Y} {segment.End.X},{segment.End.Y}")
                           : LayoutScene.Format($" L{segment.End.X},{segment.End.Y}"));
    }

    #endregion
}
