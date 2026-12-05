using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using RGB.NET.Core;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Views;

/// <summary>
/// Draws what is edited on top of a <see cref="LayoutLayer"/>: the handles of the selected LED, the moved or resized LEDs while they are dragged, the selection box,
/// the LEDs that would be added and the measured distance.
/// </summary>
/// <remarks>
/// It is drawn again while zooming, panning and dragging, so it only draws a few elements. The handles carry their side in <c>data-handle</c>.
/// </remarks>
public sealed class SelectionLayer : ComponentBase
{
    #region Constants

    // The size of a handle on the screen in px
    private const double HANDLE_SIZE = 9;

    // The radius of the ends of a measurement on the screen in px
    private const double MEASURE_END = 3.5;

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
