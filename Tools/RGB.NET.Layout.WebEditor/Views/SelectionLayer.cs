using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using RGB.NET.Core;
using RGB.NET.Layout.Authoring.Shapes;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Views;

/// <summary>
/// Draws what is edited on top of a <see cref="LayoutLayer"/>: the handles of the selected LED, the moved or resized LEDs while they are dragged, the selection box,
/// the LEDs that would be added, the measured distance, the points, handles and lines of an edited shape, the shape drawn with the pen and the pieces and cuts of a sliced shape.
/// </summary>
/// <remarks>
/// It is drawn again while zooming, panning and dragging, so it only draws a few elements.
/// The handles carry their side in <c>data-handle</c>, the parts of an edited shape their <see cref="PathTarget.Name"/>.
/// </remarks>
public sealed class SelectionLayer : ComponentBase
{
    #region Constants

    // The size of a handle on the screen in px
    private const double HANDLE_SIZE = 9;

    // The radius of the ends of a measurement on the screen in px
    private const double MEASURE_END = 3.5;

    // The size of a point of an edited shape and the radius of a handle on the screen in px
    private const double NODE_SIZE = 8;
    private const double CONTROL_RADIUS = 4;

    // The size of the numbers of the pieces of a sliced shape on the screen in px
    private const double LABEL_SIZE = 13;

    private static readonly (ResizeHandle Handle, string Name, float X, float Y)[] HANDLES =
    [
        (ResizeHandle.Top | ResizeHandle.Left, "nw", 0, 0),
        (ResizeHandle.Top, "n", 0.5f, 0),
        (ResizeHandle.Top | ResizeHandle.Right, "ne", 1, 0),
        (ResizeHandle.Right, "e", 1, 0.5f),
        (ResizeHandle.Bottom | ResizeHandle.Right, "se", 1, 1),
        (ResizeHandle.Bottom, "s", 0.5f, 1),
        (ResizeHandle.Bottom | ResizeHandle.Left, "sw", 0, 1),
        (ResizeHandle.Left, "w", 0, 0.5f)
    ];

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets or sets the drawn scene, the shapes of the dragged LEDs are taken from it.
    /// </summary>
    [Parameter, EditorRequired]
    public LayoutScene Scene { get; set; } = null!;

    /// <summary>
    /// Gets or sets the selected LEDs.
    /// </summary>
    [Parameter]
    public ImmutableArray<LedLayout> Selection { get; set; } = [];

    /// <summary>
    /// Gets or sets the drag that is going on, <c>null</c> if there is none.
    /// </summary>
    [Parameter]
    public LayoutDrag? Drag { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the selected LED gets handles to resize it.
    /// </summary>
    [Parameter]
    public bool CanEdit { get; set; }

    /// <summary>
    /// Gets or sets the last measured distance, it is drawn while it is not dragged anymore.
    /// </summary>
    [Parameter]
    public LayoutDrag? Measurement { get; set; }

    /// <summary>
    /// Gets or sets the LEDs that would be added.
    /// </summary>
    [Parameter]
    public ImmutableArray<LedLayout> Preview { get; set; } = [];

    /// <summary>
    /// Gets or sets the edited shape, <c>null</c> if none is edited.
    /// </summary>
    [Parameter]
    public PathEditor? PathEditor { get; set; }

    /// <summary>
    /// Gets or sets the shape drawn with the pen, <c>null</c> if the pen is not used.
    /// </summary>
    [Parameter]
    public PenDrawing? Pen { get; set; }

    /// <summary>
    /// Gets or sets the shape that is sliced, <c>null</c> if none is.
    /// </summary>
    [Parameter]
    public SliceSession? Slice { get; set; }

    /// <summary>
    /// Gets or sets the px per mm, the handles have the same size at every zoom.
    /// </summary>
    [Parameter]
    public double Scale { get; set; } = 1;

    private LayoutScene? _indexedScene;
    private Dictionary<string, SceneLed> _sceneLeds = [];

    #endregion

    #region Methods

    /// <summary>
    /// Gets the side or corner of a handle by the name in its <c>data-handle</c>.
    /// </summary>
    /// <param name="name">The name, like "nw".</param>
    /// <returns>The side or corner, <see cref="ResizeHandle.None"/> if the name is no handle.</returns>
    public static ResizeHandle GetHandle(string? name) => HANDLES.FirstOrDefault(x => x.Name == name).Handle;

    /// <inheritdoc />
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        if (!ReferenceEquals(_indexedScene, Scene))
        {
            _indexedScene = Scene;
            _sceneLeds = Scene.Leds.GroupBy(x => x.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(x => x.Key, x => x.First(), StringComparer.OrdinalIgnoreCase);
        }

        builder.OpenElement(0, "g");
        builder.AddAttribute(1, "class", "overlay");

        switch (Drag)
        {
            case { Kind: DragKind.Move } drag:
                foreach (LedLayout led in drag.Leds)
                {
                    builder.OpenRegion(2);
                    AddGhost(builder, led, (float)(led.X + drag.OffsetX), (float)(led.Y + drag.OffsetY), led.Width, led.Height);
                    builder.CloseRegion();
                }
                break;

            case { Kind: DragKind.Resize } drag:
                Rectangle bounds = drag.Bounds;
                builder.OpenRegion(3);
                AddGhost(builder, drag.Leds[0], bounds.Location.X, bounds.Location.Y, bounds.Size.Width, bounds.Size.Height);
                builder.CloseRegion();
                break;

            case { Kind: DragKind.Box } drag:
                builder.OpenElement(4, "rect");
                builder.AddAttribute(5, "class", "select-box");
                builder.AddAttribute(6, "x", LayoutScene.Format(drag.Bounds.Location.X));
                builder.AddAttribute(7, "y", LayoutScene.Format(drag.Bounds.Location.Y));
                builder.AddAttribute(8, "width", LayoutScene.Format(drag.Bounds.Size.Width));
                builder.AddAttribute(9, "height", LayoutScene.Format(drag.Bounds.Size.Height));
                builder.CloseElement();
                break;

            case null when CanEdit && (Selection is [{ Width: > 0, Height: > 0 } selected]):
                builder.OpenRegion(10);
                AddHandles(builder, selected);
                builder.CloseRegion();
                break;
        }

        foreach (LedLayout led in Preview.IsDefault ? [] : Preview)
        {
            builder.OpenRegion(11);
            LayoutLayer.AddShape(builder, "preview", led.Shape, led.ShapeData, LayoutScene.Format($"matrix({led.Width} 0 0 {led.Height} {led.X} {led.Y})"), led.X, led.Y, led.Width, led.Height);
            builder.CloseRegion();
        }

        if ((Drag is { Kind: DragKind.Measure } ? Drag : Measurement) is { } measure)
        {
            builder.OpenRegion(12);
            AddMeasure(builder, measure);
            builder.CloseRegion();
        }

        // Not while the LED is moved as a whole
        if ((PathEditor is { } editor) && (Drag == null))
        {
            builder.OpenRegion(13);
            AddPath(builder, editor);
            builder.CloseRegion();
        }

        if (Pen is { Nodes.Count: > 0 } pen)
        {
            builder.OpenRegion(14);
            AddPen(builder, pen);
            builder.CloseRegion();
        }

        if (Slice is { } slice)
        {
            builder.OpenRegion(15);
            AddSlice(builder, slice);
            builder.CloseRegion();
        }

        builder.CloseElement();
    }

    private void AddGhost(RenderTreeBuilder builder, LedLayout led, float x, float y, float width, float height)
    {
        Shape shape = Shape.Rectangle;
        string? path = null;
        if (_sceneLeds.TryGetValue(led.Id, out SceneLed? sceneLed))
        {
            shape = sceneLed.Shape;
            path = sceneLed.Path;
        }

        string transform = LayoutScene.Format($"matrix({width} 0 0 {height} {x} {y})");
        LayoutLayer.AddShape(builder, "ghost", shape, path, transform, x, y, width, height);
    }

    private void AddMeasure(RenderTreeBuilder builder, LayoutDrag measure)
    {
        builder.OpenElement(0, "line");
        builder.AddAttribute(1, "class", "measure-line");
        builder.AddAttribute(2, "x1", LayoutScene.Format(measure.StartX));
        builder.AddAttribute(3, "y1", LayoutScene.Format(measure.StartY));
        builder.AddAttribute(4, "x2", LayoutScene.Format(measure.EndX));
        builder.AddAttribute(5, "y2", LayoutScene.Format(measure.EndY));
        builder.CloseElement();

        double radius = MEASURE_END / Scale;
        foreach ((double x, double y) in (ReadOnlySpan<(double, double)>)[(measure.StartX, measure.StartY), (measure.EndX, measure.EndY)])
        {
            builder.OpenElement(6, "circle");
            builder.AddAttribute(7, "class", "measure-end");
            builder.AddAttribute(8, "cx", LayoutScene.Format(x));
            builder.AddAttribute(9, "cy", LayoutScene.Format(y));
            builder.AddAttribute(10, "r", LayoutScene.Format(radius));
            builder.CloseElement();
        }
    }

    // The shape, its lines to double-click, the handles of the selected point and its neighbours and the points
    private void AddPath(RenderTreeBuilder builder, PathEditor editor)
    {
        ShapeOutline outline = editor.Outline;

        builder.OpenElement(0, "path");
        builder.AddAttribute(1, "class", "path-fill");
        builder.AddAttribute(2, "d", outline.ToString());
        builder.CloseElement();

        for (int f = 0; f < outline.Figures.Length; f++)
        {
            ShapeFigure figure = outline.Figures[f];
            for (int i = 0; i < figure.Segments.Length; i++)
            {
                builder.OpenElement(3, "path");
                builder.AddAttribute(4, "class", "path-segment");
                builder.AddAttribute(5, "data-handle", new PathTarget(PathPart.Segment, f, i).Name);
                builder.AddAttribute(6, "d", GetSegmentData(figure.GetStart(i), figure.Segments[i]));
                builder.CloseElement();
            }
        }

        if (editor.Selected is { } selected)
        {
            ShapeFigure figure = outline.Figures[selected.Figure];
            int count = figure.Segments.Length;
            foreach (int node in (ReadOnlySpan<int>)[(selected.Index + count - 1) % count, selected.Index, (selected.Index + 1) % count])
                foreach (bool isIn in (ReadOnlySpan<bool>)[true, false])
                {
                    if (PathEditor.GetHandle(figure, node, isIn) is not { } handle) continue;

                    ShapePoint point = figure.Segments[node].End;
                    builder.OpenElement(7, "line");
                    builder.AddAttribute(8, "class", "path-handle-line");
                    builder.AddAttribute(9, "x1", LayoutScene.Format(point.X));
                    builder.AddAttribute(10, "y1", LayoutScene.Format(point.Y));
                    builder.AddAttribute(11, "x2", LayoutScene.Format(handle.X));
                    builder.AddAttribute(12, "y2", LayoutScene.Format(handle.Y));
                    builder.CloseElement();

                    builder.OpenElement(13, "circle");
                    builder.AddAttribute(14, "class", "path-handle");
                    builder.AddAttribute(15, "data-handle", new PathTarget(isIn ? PathPart.In : PathPart.Out, selected.Figure, node).Name);
                    builder.AddAttribute(16, "cx", LayoutScene.Format(handle.X));
                    builder.AddAttribute(17, "cy", LayoutScene.Format(handle.Y));
                    builder.AddAttribute(18, "r", LayoutScene.Format(CONTROL_RADIUS / Scale));
                    builder.CloseElement();
                }
        }

        // Smooth points are round, corners square
        double size = NODE_SIZE / Scale;
        for (int f = 0; f < outline.Figures.Length; f++)
        {
            ShapeFigure figure = outline.Figures[f];
            for (int i = 0; i < figure.Segments.Length; i++)
            {
                PathTarget node = new(PathPart.Node, f, i);
                ShapePoint point = figure.Segments[i].End;
                bool isSmooth = PathEditor.IsSmooth(figure, i);
                builder.OpenElement(19, "rect");
                builder.AddAttribute(20, "class", $"path-node{(isSmooth ? " smooth" : null)}{(node == editor.Selected ? " selected" : null)}");
                builder.AddAttribute(21, "data-handle", node.Name);
                builder.AddAttribute(22, "x", LayoutScene.Format(point.X - (size / 2)));
                builder.AddAttribute(23, "y", LayoutScene.Format(point.Y - (size / 2)));
                builder.AddAttribute(24, "width", LayoutScene.Format(size));
                builder.AddAttribute(25, "height", LayoutScene.Format(size));
                builder.AddAttribute(26, "rx", LayoutScene.Format(isSmooth ? size / 2 : 0));
                builder.CloseElement();
            }
        }
    }

    // The drawn shape, the handles of the last point and the points, the first one closes the shape
    private void AddPen(RenderTreeBuilder builder, PenDrawing pen)
    {
        builder.OpenElement(0, "path");
        builder.AddAttribute(1, "class", pen.IsClosed ? "pen-path closed" : "pen-path");
        builder.AddAttribute(2, "d", pen.ToPreviewData());
        builder.CloseElement();

        PenNode last = pen.Nodes[^1];
        if (!pen.IsClosed && (last.HandleIn is { } handleIn) && (last.HandleOut is { } handleOut))
        {
            builder.OpenElement(3, "line");
            builder.AddAttribute(4, "class", "path-handle-line");
            builder.AddAttribute(5, "x1", LayoutScene.Format(handleIn.X));
            builder.AddAttribute(6, "y1", LayoutScene.Format(handleIn.Y));
            builder.AddAttribute(7, "x2", LayoutScene.Format(handleOut.X));
            builder.AddAttribute(8, "y2", LayoutScene.Format(handleOut.Y));
            builder.CloseElement();

            foreach (ShapePoint handle in (ReadOnlySpan<ShapePoint>)[handleIn, handleOut])
            {
                builder.OpenElement(9, "circle");
                builder.AddAttribute(10, "class", "pen-handle");
                builder.AddAttribute(11, "cx", LayoutScene.Format(handle.X));
                builder.AddAttribute(12, "cy", LayoutScene.Format(handle.Y));
                builder.AddAttribute(13, "r", LayoutScene.Format(CONTROL_RADIUS / Scale));
                builder.CloseElement();
            }
        }

        double size = NODE_SIZE / Scale;
        for (int i = 0; i < pen.Nodes.Count; i++)
        {
            PenNode node = pen.Nodes[i];
            bool isStart = (i == 0) && pen.CanClose && !pen.IsClosed;
            builder.OpenElement(14, "rect");
            builder.AddAttribute(15, "class", isStart ? "pen-node start" : "pen-node");
            builder.AddAttribute(16, "x", LayoutScene.Format(node.Point.X - (size / 2)));
            builder.AddAttribute(17, "y", LayoutScene.Format(node.Point.Y - (size / 2)));
            builder.AddAttribute(18, "width", LayoutScene.Format(size));
            builder.AddAttribute(19, "height", LayoutScene.Format(size));
            builder.AddAttribute(20, "rx", LayoutScene.Format(node.HandleOut != null ? size / 2 : 0));
            builder.CloseElement();
        }
    }

    // The pieces with their numbers, every other one darker, and the cuts with their ends
    private void AddSlice(RenderTreeBuilder builder, SliceSession slice)
    {
        bool isSliced = slice.Pieces.Length > 1;
        for (int i = 0; i < slice.Pieces.Length; i++)
        {
            builder.OpenElement(0, "path");
            builder.AddAttribute(1, "class", slice.Error != null ? "slice-piece error" : (slice.Numbers[i] % 2) == 1 ? "slice-piece alt" : "slice-piece");
            builder.AddAttribute(2, "data-handle", new SliceTarget(true, i).Name);
            builder.AddAttribute(3, "d", slice.Pieces[i].ToString());
            builder.CloseElement();
        }

        if (isSliced)
            for (int i = 0; i < slice.Pieces.Length; i++)
            {
                ShapeBounds bounds = slice.Pieces[i].Bounds;
                builder.OpenElement(4, "text");
                builder.AddAttribute(5, "class", "slice-label");
                builder.AddAttribute(6, "x", LayoutScene.Format(bounds.X + (bounds.Width / 2)));
                builder.AddAttribute(7, "y", LayoutScene.Format(bounds.Y + (bounds.Height / 2)));
                builder.AddAttribute(8, "font-size", LayoutScene.Format(LABEL_SIZE / Scale));
                builder.AddContent(9, (slice.Numbers[i] + 1).ToString(CultureInfo.InvariantCulture));
                builder.CloseElement();
            }

        double radius = CONTROL_RADIUS / Scale;
        for (int i = 0; i < slice.Cuts.Count; i++)
        {
            (ShapePoint a, ShapePoint b) = slice.Cuts[i];
            bool isSelected = slice.SelectedCut == i;
            foreach (string cssClass in (ReadOnlySpan<string>)["slice-cut-hit", isSelected ? "slice-cut selected" : "slice-cut"])
            {
                builder.OpenElement(10, "line");
                builder.AddAttribute(11, "class", cssClass);
                builder.AddAttribute(12, "data-handle", new SliceTarget(false, i).Name);
                builder.AddAttribute(13, "x1", LayoutScene.Format(a.X));
                builder.AddAttribute(14, "y1", LayoutScene.Format(a.Y));
                builder.AddAttribute(15, "x2", LayoutScene.Format(b.X));
                builder.AddAttribute(16, "y2", LayoutScene.Format(b.Y));
                builder.CloseElement();
            }

            foreach ((char end, ShapePoint point) in (ReadOnlySpan<(char, ShapePoint)>)[('a', a), ('b', b)])
            {
                builder.OpenElement(17, "circle");
                builder.AddAttribute(18, "class", "slice-end");
                builder.AddAttribute(19, "data-handle", new SliceTarget(false, i, end).Name);
                builder.AddAttribute(20, "cx", LayoutScene.Format(point.X));
                builder.AddAttribute(21, "cy", LayoutScene.Format(point.Y));
                builder.AddAttribute(22, "r", LayoutScene.Format(radius));
                builder.CloseElement();
            }
        }
    }

    private static string GetSegmentData(ShapePoint start, ShapeSegment segment)
        => segment.IsCurve
               ? LayoutScene.Format($"M{start.X},{start.Y} C{segment.Control1.X},{segment.Control1.Y} {segment.Control2.X},{segment.Control2.Y} {segment.End.X},{segment.End.Y}")
               : LayoutScene.Format($"M{start.X},{start.Y} L{segment.End.X},{segment.End.Y}");

    private void AddHandles(RenderTreeBuilder builder, LedLayout led)
    {
        double size = HANDLE_SIZE / Scale;
        foreach ((_, string name, float x, float y) in HANDLES)
        {
            builder.OpenElement(0, "rect");
            builder.AddAttribute(1, "class", $"handle {name}");
            builder.AddAttribute(2, "data-handle", name);
            builder.AddAttribute(3, "x", LayoutScene.Format((led.X + (x * led.Width)) - (size / 2)));
            builder.AddAttribute(4, "y", LayoutScene.Format((led.Y + (y * led.Height)) - (size / 2)));
            builder.AddAttribute(5, "width", LayoutScene.Format(size));
            builder.AddAttribute(6, "height", LayoutScene.Format(size));
            builder.CloseElement();
        }
    }

    #endregion
}
