using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using RGB.NET.Core;
using RGB.NET.Layout.Authoring;
using RGB.NET.Layout.Authoring.Shapes;

namespace RGB.NET.Layout.WebEditor.Editing;

/// <summary>
/// Represents what of a path is pointed at.
/// </summary>
public enum PathPart
{
    /// <summary>
    /// A point, the end of segment <see cref="PathTarget.Index"/>.
    /// </summary>
    Node,

    /// <summary>
    /// The handle a curve comes into a point with, the second control point of the segment that ends at it.
    /// </summary>
    In,

    /// <summary>
    /// The handle a curve leaves a point with, the first control point of the segment after it.
    /// </summary>
    Out,

    /// <summary>
    /// A segment, a line or curve between two points.
    /// </summary>
    Segment
}

/// <summary>
/// Represents a point, handle or segment of a path, named like "node:0:3" in the view.
/// </summary>
/// <param name="Part">What is pointed at.</param>
/// <param name="Figure">The index of the figure.</param>
/// <param name="Index">The index of the point or segment in the figure.</param>
public readonly record struct PathTarget(PathPart Part, int Figure, int Index)
{
    #region Properties & Fields

    /// <summary>
    /// Gets the name the view gives the target, like "node:0:3".
    /// </summary>
    public string Name => string.Create(CultureInfo.InvariantCulture, $"{Part.ToString().ToLowerInvariant()}:{Figure}:{Index}");

    #endregion

    #region Methods

    /// <summary>
    /// Gets the target by its name in the view.
    /// </summary>
    /// <param name="name">The name, like "node:0:3".</param>
    /// <returns>The target, <c>null</c> if the name is no part of a path.</returns>
    public static PathTarget? Parse(string? name)
    {
        string[] parts = name?.Split(':') ?? [];
        // By name only, Enum.TryParse takes numbers too
        if ((parts.Length != 3) || !Enum.GetNames<PathPart>().Contains(parts[0], StringComparer.OrdinalIgnoreCase) || !Enum.TryParse(parts[0], true, out PathPart part)
         || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int figure)
         || !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int index))
            return null;

        return new PathTarget(part, figure, index);
    }

    #endregion
}

/// <summary>
/// Edits the shape of a LED or the outline of the device as a path with curves: its points and handles are dragged, points are added, removed and made corners or smooth.
/// The path is edited in mm, so points can be dragged out of the LED; every change fits the LED to its shape again.
/// The device starts at 0,0 and its size is fitted to the outline. An outline that goes left of or above it moves 0,0 there and the LEDs along with it.
/// </summary>
/// <remarks>
/// The path follows the LED or device, a change is made to the layout and comes back through <see cref="Sync(LedLayout)"/>, so undo works like for every change.
/// Only a drag is shown before it is made.
/// </remarks>
public sealed class PathEditor
{
    #region Constants

    private const string TOO_FEW = "A shape needs at least 3 points.";

    // The sine of the angle two handles may be off a line and still be smooth
    private const double SMOOTH = 0.001;

    // Positions on a segment that are tried to find the closest one to a point
    private const int SAMPLES = 64;

    #endregion

    #region Properties & Fields

    private ShapeOutline _synced;
    private ShapePoint _grab;
    private ShapePoint _grabbed;
    private Size _unit;
    private SnapMode _mode;
    private bool _wasSmooth;

    /// <summary>
    /// Gets the id of the edited LED, <c>null</c> if the outline of the device is edited.
    /// </summary>
    public string? LedId { get; }

    /// <summary>
    /// Gets a value indicating whether the outline of the device is edited.
    /// </summary>
    public bool IsDevice => LedId == null;

    /// <summary>
    /// Gets the path in mm, while a drag goes on with the drag.
    /// </summary>
    public ShapeOutline Outline { get; private set; }

    /// <summary>
    /// Gets the selected point, its handles are shown.
    /// </summary>
    public PathTarget? Selected { get; private set; }

    /// <summary>
    /// Gets the point or handle that is dragged, <c>null</c> if there is no drag.
    /// </summary>
    public PathTarget? Dragged { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the drag changed the path.
    /// </summary>
    public bool HasChange => (Dragged != null) && !ReferenceEquals(Outline, _synced);

    #endregion

    #region Constructors

    private PathEditor(string? ledId, ShapeOutline outline)
    {
        LedId = ledId;
        Outline = _synced = outline;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Starts editing the shape of a LED. A rectangle or circle becomes a path.
    /// </summary>
    /// <param name="led">The LED.</param>
    /// <returns>The editor, <c>null</c> if the path of the LED is invalid.</returns>
    public static PathEditor? Create(LedLayout led)
    {
        ArgumentNullException.ThrowIfNull(led);

        return GetOutline(led) is { } outline ? new PathEditor(led.Id, outline) : null;
    }

    /// <summary>
    /// Gets the shape of a LED as a path in mm. A rectangle or circle becomes a path.
    /// </summary>
    /// <param name="led">The LED.</param>
    /// <returns>The path, <c>null</c> if the path of the LED is invalid or empty.</returns>
    public static ShapeOutline? GetOutline(LedLayout led)
    {
        ArgumentNullException.ThrowIfNull(led);

        ShapeOutline? outline = led.Shape switch
        {
            Shape.Circle => ShapeOutline.Ellipse,
            Shape.Custom when (led.ShapeData != null) && ShapeOutline.TryParse(led.ShapeData, out ShapeOutline? parsed, out _) => parsed,
            Shape.Custom => null,
            _ => ShapeOutline.Rectangle
        };

        return outline is { Figures.IsEmpty: false } ? outline.Transform(led.Width, led.Height, led.X, led.Y) : null;
    }

    /// <summary>
    /// Starts editing the outline of a device. A rectangle or circle becomes a path.
    /// </summary>
    /// <param name="layout">The layout of the device.</param>
    /// <returns>The editor, <c>null</c> if the path of the device is invalid.</returns>
    public static PathEditor? Create(DeviceLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);

        return GetOutline(layout) is { } outline ? new PathEditor(null, outline) : null;
    }

    /// <summary>
    /// Gets the outline of a device as a path in mm, from 0,0. A rectangle or circle becomes a path.
    /// A device without a size gets the size of its LEDs.
    /// </summary>
    /// <param name="layout">The layout of the device.</param>
    /// <returns>The path, <c>null</c> if the path of the device is invalid or empty.</returns>
    public static ShapeOutline? GetOutline(DeviceLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);

        ShapeOutline? outline = layout.Shape switch
        {
            Shape.Circle => ShapeOutline.Ellipse,
            Shape.Custom when (layout.ShapeData != null) && ShapeOutline.TryParse(layout.ShapeData, out ShapeOutline? parsed, out _) => parsed,
            Shape.Custom => null,
            _ => ShapeOutline.Rectangle
        };

        Rectangle bounds = LayoutDrawing.GetBounds(layout);
        double width = layout.Width > 0 ? layout.Width : Math.Max(bounds.Location.X + bounds.Size.Width, 1);
        double height = layout.Height > 0 ? layout.Height : Math.Max(bounds.Location.Y + bounds.Size.Height, 1);
        return outline is { Figures.IsEmpty: false } ? outline.Transform(width, height, 0, 0) : null;
    }

    /// <summary>
    /// Changes the outline of the device of a layout to a path in mm: its size is fitted to the path from 0,0 and the path put in 0 to 1 of it.
    /// A path that goes left of or above 0,0 moves 0,0 there, the LEDs of the layout and its variants are moved along, so they stay where they are on the device.
    /// The view is moved along as well.
    /// </summary>
    /// <param name="document">The layout.</param>
    /// <param name="outline">The path in mm.</param>
    /// <returns>The reason the outline cannot be changed, <c>null</c> if it was.</returns>
    public static string? ApplyToDevice(LayoutDocument document, ShapeOutline outline)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(outline);

        // Rounded up to 0.01 mm like the box of a LED
        ShapeBounds bounds = outline.Bounds;
        double offsetX = bounds.X < 0 ? Math.Ceiling(Math.Round(-bounds.X * 100, 6)) / 100 : 0;
        double offsetY = bounds.Y < 0 ? Math.Ceiling(Math.Round(-bounds.Y * 100, 6)) / 100 : 0;
        if ((offsetX != 0) || (offsetY != 0))
        {
            outline = outline.Transform(1, 1, offsetX, offsetY);
            bounds = outline.Bounds;
        }

        double width = Math.Ceiling(Math.Round(bounds.Right * 100, 6)) / 100;
        double height = Math.Ceiling(Math.Round(bounds.Bottom * 100, 6)) / 100;
        if ((width <= 0) || (height <= 0) || (bounds.Width <= 0) || (bounds.Height <= 0)) return "The outline has no width or no height.";

        string path = outline.Transform(1 / width, 1 / height, 0, 0).ToString();
        string? error = document.ChangeDevice(device =>
        {
            device.Width = (float)width;
            device.Height = (float)height;
            device.Shape = Shape.Custom;
            device.ShapeData = path;

            if ((offsetX == 0) && (offsetY == 0)) return;

            Size unit = device.Unit;
            LedLayout Move(LedLayout led) => LayoutChanges.Change(led, x =>
            {
                x.X = Snapping.Clean(led.X + offsetX, unit.Width);
                x.Y = Snapping.Clean(led.Y + offsetY, unit.Height);
            });

            device.Leds = [.. device.Leds.Select(Move)];
            device.Variants = device.Variants.ToImmutableDictionary(x => x.Key, x => new LayoutVariant { Leds = [.. x.Value.Leds.Select(Move)], RemovedLeds = x.Value.RemovedLeds });
        });

        // Everything stays where it is on the screen
        if ((error == null) && ((offsetX != 0) || (offsetY != 0)))
            document.Viewport.Pan(-offsetX * document.Viewport.Scale, -offsetY * document.Viewport.Scale);

        return error;
    }

    /// <summary>
    /// Changes the edited LED or device of a layout to a path in mm, see <see cref="Apply(LayoutDocument, string, ShapeOutline)"/> and <see cref="ApplyToDevice"/>.
    /// </summary>
    /// <param name="document">The layout.</param>
    /// <param name="outline">The path in mm.</param>
    /// <returns>The reason the shape cannot be changed, <c>null</c> if it was.</returns>
    public string? Apply(LayoutDocument document, ShapeOutline outline) => LedId == null ? ApplyToDevice(document, outline) : Apply(document, LedId, outline);

    /// <summary>
    /// Changes the edited LED of a layout to a path in mm: its box is fitted to the path and the path put in 0 to 1 of it.
    /// </summary>
    /// <param name="document">The layout, the LED has to be the only selected one.</param>
    /// <param name="ledId">The id of the LED.</param>
    /// <param name="outline">The path in mm.</param>
    /// <returns>The reason the shape cannot be changed, <c>null</c> if it was.</returns>
    public static string? Apply(LayoutDocument document, string ledId, ShapeOutline outline)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(ledId);
        ArgumentNullException.ThrowIfNull(outline);

        if (document.Selection is not [{ } led] || !string.Equals(led.Id, ledId, StringComparison.OrdinalIgnoreCase)) return "Select the LED to change its shape.";
        if (outline.FitToBounds() is not { } fit) return "The shape has no width or no height.";

        return document.ChangeSelection(draft =>
        {
            draft.X = (float)fit.Box.X;
            draft.Y = (float)fit.Box.Y;
            draft.Width = (float)fit.Box.Width;
            draft.Height = (float)fit.Box.Height;
            draft.Shape = Shape.Custom;
            draft.ShapeData = fit.Path.ToString();
        });
    }

    /// <summary>
    /// Takes the shape of the LED again, after it was changed or undone. A drag keeps its path.
    /// </summary>
    /// <param name="led">The LED.</param>
    public void Sync(LedLayout led)
    {
        ArgumentNullException.ThrowIfNull(led);

        if ((Dragged != null) || (GetOutline(led) is not { } outline)) return;

        Outline = _synced = outline;
        if (Selected is { } selected && !IsNode(selected))
            Selected = null;
    }

    /// <summary>
    /// Takes the outline of the device again, after it was changed or undone. A drag keeps its path.
    /// </summary>
    /// <param name="layout">The layout of the device.</param>
    public void Sync(DeviceLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);

        if ((Dragged != null) || (GetOutline(layout) is not { } outline)) return;

        Outline = _synced = outline;
        if (Selected is { } selected && !IsNode(selected))
            Selected = null;
    }

    /// <summary>
    /// Selects a point, <c>null</c> selects none.
    /// </summary>
    /// <param name="node">The point.</param>
    public void Select(PathTarget? node) => Selected = (node is { Part: PathPart.Node } target) && IsNode(target) ? target : null;

    /// <summary>
    /// Starts dragging a point or handle. A dragged point is selected.
    /// </summary>
    /// <param name="target">The point or handle.</param>
    /// <param name="x">The horizontal position the drag starts at in mm.</param>
    /// <param name="y">The vertical position the drag starts at in mm.</param>
    /// <param name="unit">The unit of the layout, for the grid.</param>
    /// <param name="mode">The grid points are put on, handles are not.</param>
    /// <returns><c>true</c> if the target can be dragged; otherwise, <c>false</c>.</returns>
    public bool StartDrag(PathTarget target, double x, double y, Size unit, SnapMode mode)
    {
        if (!IsNode(target)) return false;

        ShapeFigure figure = Outline.Figures[target.Figure];
        ShapePoint? grabbed = target.Part switch
        {
            PathPart.Node => figure.Segments[target.Index].End,
            PathPart.In or PathPart.Out => GetHandle(figure, target.Index, target.Part == PathPart.In),
            _ => null
        };
        if (grabbed == null) return false;

        Dragged = target;
        _grabbed = grabbed.Value;
        _grab = new ShapePoint(x, y);
        _unit = unit;
        _mode = mode;
        _wasSmooth = IsSmooth(figure, target.Index);
        _synced = Outline;

        if (target.Part == PathPart.Node) Selected = target;
        return true;
    }

    /// <summary>
    /// Updates where the drag is.
    /// </summary>
    /// <param name="x">The horizontal position in mm.</param>
    /// <param name="y">The vertical position in mm.</param>
    /// <param name="isFree"><c>true</c> to ignore the grid and let the handles of a smooth point go apart, like with alt held.</param>
    public void UpdateDrag(double x, double y, bool isFree)
    {
        if (Dragged is not { } target) return;

        ShapePoint position = _grabbed + (new ShapePoint(x, y) - _grab);
        ShapeFigure figure = _synced.Figures[target.Figure];
        if (target.Part == PathPart.Node)
        {
            SnapMode mode = isFree ? SnapMode.Off : _mode;
            position = new ShapePoint(Snapping.Snap(position.X, _unit.Width, mode), Snapping.Snap(position.Y, _unit.Height, mode));
            if (position == _grabbed)
            {
                Outline = _synced;
                return;
            }

            Outline = Replace(_synced, target.Figure, MoveNode(figure, target.Index, position));
        }
        else
            Outline = Replace(_synced, target.Figure, MoveHandle(figure, target.Index, target.Part == PathPart.In, position, _wasSmooth && !isFree));
    }

    /// <summary>
    /// Ends the drag.
    /// </summary>
    /// <param name="x">The horizontal position in mm.</param>
    /// <param name="y">The vertical position in mm.</param>
    /// <param name="isFree"><c>true</c> to ignore the grid and let the handles of a smooth point go apart.</param>
    /// <returns>The changed path to make, <c>null</c> if nothing changed.</returns>
    public ShapeOutline? EndDrag(double x, double y, bool isFree)
    {
        if (Dragged == null) return null;

        UpdateDrag(x, y, isFree);
        ShapeOutline? changed = HasChange ? Outline : null;
        Dragged = null;
        return changed;
    }

    /// <summary>
    /// Cancels the drag, the path is as before.
    /// </summary>
    public void CancelDrag()
    {
        Dragged = null;
        Outline = _synced;
    }

    /// <summary>
    /// Adds a point on a segment, where it is closest to a position. The shape stays the same, the point is selected.
    /// </summary>
    /// <param name="segment">The segment.</param>
    /// <param name="x">The horizontal position in mm.</param>
    /// <param name="y">The vertical position in mm.</param>
    /// <returns>The changed path, <c>null</c> if there is no such segment.</returns>
    public ShapeOutline? Insert(PathTarget segment, double x, double y)
    {
        if ((segment.Part != PathPart.Segment) || !IsNode(segment)) return null;

        ShapeFigure figure = Outline.Figures[segment.Figure];
        ShapePoint start = figure.GetStart(segment.Index);
        double t = FindClosest(start, figure.Segments[segment.Index], new ShapePoint(x, y));
        (ShapeSegment first, ShapeSegment second) = figure.Segments[segment.Index].Split(start, t);

        List<ShapeSegment> segments = [.. figure.Segments];
        segments[segment.Index] = second;
        segments.Insert(segment.Index, first);

        Selected = new PathTarget(PathPart.Node, segment.Figure, segment.Index);
        return Replace(Outline, segment.Figure, new ShapeFigure(segments));
    }

    /// <summary>
    /// Removes the selected point, its two segments become one with the outer handles.
    /// </summary>
    /// <param name="error">The reason the point cannot be removed, like the last 3 points of a figure.</param>
    /// <returns>The changed path, <c>null</c> if nothing is selected or it cannot be removed.</returns>
    public ShapeOutline? DeleteSelected(out string? error)
    {
        error = null;
        if (Selected is not { } node) return null;

        ShapeFigure figure = Outline.Figures[node.Figure];
        if (figure.Segments.Length <= 3)
        {
            error = TOO_FEW;
            return null;
        }

        int next = (node.Index + 1) % figure.Segments.Length;
        ShapeSegment before = figure.Segments[node.Index];
        ShapeSegment after = figure.Segments[next];
        ShapeSegment merged = !before.IsCurve && !after.IsCurve
                                  ? ShapeSegment.Line(after.End)
                                  : ShapeSegment.Curve(before.IsCurve ? before.Control1 : figure.GetStart(node.Index), after.IsCurve ? after.Control2 : after.End, after.End);

        List<ShapeSegment> segments = [.. figure.Segments];
        segments[next] = merged;
        segments.RemoveAt(node.Index);

        Selected = null;
        return Replace(Outline, node.Figure, new ShapeFigure(segments));
    }

    /// <summary>
    /// Makes the selected point a corner if it is smooth: its handles are removed. Otherwise it is made smooth,
    /// with handles along the line between the points next to it, a third of the way to them.
    /// </summary>
    /// <returns>The changed path, <c>null</c> if nothing is selected.</returns>
    public ShapeOutline? ToggleSelected()
    {
        if (Selected is not { } node) return null;

        ShapeFigure figure = Outline.Figures[node.Figure];
        return Replace(Outline, node.Figure, IsSmooth(figure, node.Index) ? MakeCorner(figure, node.Index) : MakeSmooth(figure, node.Index));
    }

    /// <summary>
    /// Moves the selected point, like with the arrow keys.
    /// </summary>
    /// <param name="x">The horizontal distance in mm.</param>
    /// <param name="y">The vertical distance in mm.</param>
    /// <returns>The changed path, <c>null</c> if nothing is selected.</returns>
    public ShapeOutline? MoveSelected(double x, double y)
    {
        if (Selected is not { } node) return null;

        ShapeFigure figure = Outline.Figures[node.Figure];
        ShapePoint position = figure.Segments[node.Index].End + new ShapePoint(x, y);
        return Replace(Outline, node.Figure, MoveNode(figure, node.Index, position));
    }

    /// <summary>
    /// Gets a handle of a point.
    /// </summary>
    /// <param name="figure">The figure.</param>
    /// <param name="node">The index of the point.</param>
    /// <param name="isIn"><c>true</c> for the handle the curve comes in with, <c>false</c> for the one it leaves with.</param>
    /// <returns>The handle, <c>null</c> if the segment is a line or the handle is on the point.</returns>
    public static ShapePoint? GetHandle(ShapeFigure figure, int node, bool isIn)
    {
        ArgumentNullException.ThrowIfNull(figure);

        ShapePoint point = figure.Segments[node].End;
        ShapeSegment segment = figure.Segments[isIn ? node : (node + 1) % figure.Segments.Length];
        if (!segment.IsCurve) return null;

        ShapePoint handle = isIn ? segment.Control2 : segment.Control1;
        return handle == point ? null : handle;
    }

    /// <summary>
    /// Checks if a point is smooth: it has two handles on a line through it.
    /// </summary>
    /// <param name="figure">The figure.</param>
    /// <param name="node">The index of the point.</param>
    /// <returns><c>true</c> if the point is smooth; otherwise, <c>false</c>.</returns>
    public static bool IsSmooth(ShapeFigure figure, int node)
    {
        ArgumentNullException.ThrowIfNull(figure);

        if ((GetHandle(figure, node, true) is not { } handleIn) || (GetHandle(figure, node, false) is not { } handleOut)) return false;

        ShapePoint point = figure.Segments[node].End;
        ShapePoint a = handleIn - point;
        ShapePoint b = handleOut - point;
        double lengths = Length(a) * Length(b);
        return (((a.X * b.Y) - (a.Y * b.X)) / lengths is > -SMOOTH and < SMOOTH) && (((a.X * b.X) + (a.Y * b.Y)) < 0);
    }

    private bool IsNode(PathTarget target)
        => (target.Figure >= 0) && (target.Figure < Outline.Figures.Length) && (target.Index >= 0) && (target.Index < Outline.Figures[target.Figure].Segments.Length);

    private static ShapeOutline Replace(ShapeOutline outline, int index, ShapeFigure figure)
    {
        ShapeFigure[] figures = [.. outline.Figures];
        figures[index] = figure;
        return new ShapeOutline(figures);
    }

    // The handles go with the point
    private static ShapeFigure MoveNode(ShapeFigure figure, int node, ShapePoint position)
    {
        ShapePoint offset = position - figure.Segments[node].End;
        ShapeSegment[] segments = [.. figure.Segments];
        int next = (node + 1) % segments.Length;

        ShapeSegment segment = segments[node];
        segments[node] = segment.IsCurve ? ShapeSegment.Curve(segment.Control1, segment.Control2 + offset, position) : ShapeSegment.Line(position);

        // A figure of one curve ends where it starts
        ShapeSegment after = segments[next];
        if (after.IsCurve) segments[next] = after with { Control1 = after.Control1 + offset };

        return new ShapeFigure(segments);
    }

    // A smooth point keeps its handles on a line, the other one keeps its length
    private static ShapeFigure MoveHandle(ShapeFigure figure, int node, bool isIn, ShapePoint position, bool keepSmooth)
    {
        ShapeSegment[] segments = [.. figure.Segments];
        int next = (node + 1) % segments.Length;
        ShapePoint point = segments[node].End;

        if (isIn)
            segments[node] = segments[node] with { Control2 = position };
        else
            segments[next] = segments[next] with { Control1 = position };

        if (keepSmooth && (position != point))
        {
            ShapePoint direction = point - position;
            direction *= 1 / Length(direction);
            if (isIn)
                segments[next] = segments[next] with { Control1 = point + (direction * Length(segments[next].Control1 - point)) };
            else
                segments[node] = segments[node] with { Control2 = point + (direction * Length(segments[node].Control2 - point)) };
        }

        return new ShapeFigure(segments);
    }

    // Curves without handles are lines again
    private static ShapeFigure MakeCorner(ShapeFigure figure, int node)
    {
        ShapeSegment[] segments = [.. figure.Segments];
        int next = (node + 1) % segments.Length;
        ShapePoint point = segments[node].End;

        segments[node] = ToLine(figure.GetStart(node), segments[node] with { Control2 = point });
        segments[next] = ToLine(point, segments[next] with { Control1 = point });
        return new ShapeFigure(segments);
    }

    private static ShapeSegment ToLine(ShapePoint start, ShapeSegment segment)
        => segment.IsCurve && (segment.Control1 == start) && (segment.Control2 == segment.End) ? ShapeSegment.Line(segment.End) : segment;

    private static ShapeFigure MakeSmooth(ShapeFigure figure, int node)
    {
        ShapeSegment[] segments = [.. figure.Segments];
        int next = (node + 1) % segments.Length;
        ShapePoint previous = figure.GetStart(node);
        ShapePoint point = segments[node].End;
        ShapePoint following = segments[next].End;

        ShapePoint direction = following - previous;
        double length = Length(direction);
        if (length == 0) return figure;

        direction *= 1 / length;
        ShapeSegment before = ToCurve(previous, segments[node]);
        ShapeSegment after = ToCurve(point, segments[next]);
        segments[node] = before with { Control2 = point - (direction * (Length(point - previous) / 3)) };
        segments[next] = after with { Control1 = point + (direction * (Length(following - point) / 3)) };
        return new ShapeFigure(segments);
    }

    // A line as a curve has its handles on its points
    private static ShapeSegment ToCurve(ShapePoint start, ShapeSegment segment) => segment.IsCurve ? segment : ShapeSegment.Curve(start, segment.End, segment.End);

    // Sampled, then narrowed down around the closest sample
    private static double FindClosest(ShapePoint start, ShapeSegment segment, ShapePoint position)
    {
        double best = 0.5;
        double distance = double.MaxValue;
        for (int i = 1; i < SAMPLES; i++)
        {
            double t = (double)i / SAMPLES;
            double d = segment.PointAt(start, t).DistanceTo(position);
            if (d >= distance) continue;

            distance = d;
            best = t;
        }

        double step = 1.0 / SAMPLES;
        for (int i = 0; i < 30; i++)
        {
            step /= 2;
            double left = Math.Max(best - step, 0.001);
            double right = Math.Min(best + step, 0.999);
            if (segment.PointAt(start, left).DistanceTo(position) < segment.PointAt(start, best).DistanceTo(position)) best = left;
            else if (segment.PointAt(start, right).DistanceTo(position) < segment.PointAt(start, best).DistanceTo(position)) best = right;
        }

        return best;
    }

    private static double Length(ShapePoint vector) => Math.Sqrt((vector.X * vector.X) + (vector.Y * vector.Y));

    #endregion
}
