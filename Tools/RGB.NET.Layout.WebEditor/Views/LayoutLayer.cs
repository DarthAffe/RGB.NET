using System;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using RGB.NET.Core;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Views;

/// <summary>
/// Draws a <see cref="LayoutScene"/> into an SVG: the device, its image, the LEDs and their labels.
/// </summary>
/// <remarks>
/// Written in C#, Razor takes &lt;text&gt; as its own tag. Zooming and panning only change the SVG around it, so it is only drawn again if the scene or the selection changes.
/// </remarks>
public sealed class LayoutLayer : ComponentBase
{
    #region Constants

    // Half the size of the cross drawn for LEDs without a size, in mm
    private const float CROSS_SIZE = 1.5f;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets or sets the scene to draw.
    /// </summary>
    [Parameter, EditorRequired]
    public LayoutScene Scene { get; set; } = null!;

    /// <summary>
    /// Gets or sets the id of the selected LED.
    /// </summary>
    [Parameter]
    public string? Selected { get; set; }

    /// <summary>
    /// Gets or sets what is called with the id of a clicked LED.
    /// </summary>
    [Parameter]
    public EventCallback<string?> OnSelect { get; set; }

    private LayoutScene? _drawnScene;
    private string? _drawnSelected;

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override bool ShouldRender() => !ReferenceEquals(Scene, _drawnScene) || !string.Equals(Selected, _drawnSelected, StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc />
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        _drawnScene = Scene;
        _drawnSelected = Selected;

        builder.OpenElement(0, "g");
        builder.AddAttribute(1, "class", "scene");

        if (Scene.HasSize)
        {
            builder.OpenRegion(2);
            AddShape(builder, "device", Scene.Shape, Scene.Path, Scene.PathTransform, 0, 0, Scene.Width, Scene.Height);
            builder.CloseRegion();

            if (Scene.ImageUrl != null)
            {
                builder.OpenRegion(3);
                AddImage(builder, Scene.ImageUrl, 0, 0, Scene.Width, Scene.Height);
                builder.CloseRegion();
            }

            builder.OpenRegion(4);
            AddShape(builder, "device-outline", Scene.Shape, Scene.Path, Scene.PathTransform, 0, 0, Scene.Width, Scene.Height);
            builder.CloseRegion();
        }

        foreach (SceneLed led in Scene.Leds)
        {
            builder.OpenRegion(5);
            AddLed(builder, led);
            builder.CloseRegion();
        }

        // Labels go on top, so no neighbour covers them
        builder.OpenElement(6, "g");
        builder.AddAttribute(7, "class", "labels");
        foreach (SceneLed led in Scene.Leds)
            if (led.Label is { } label)
            {
                builder.OpenRegion(8);
                AddLabel(builder, label);
                builder.CloseRegion();
            }

        builder.CloseElement();
        builder.CloseElement();
    }

    private void AddLed(RenderTreeBuilder builder, SceneLed led)
    {
        bool isSelected = string.Equals(led.Id, Selected, StringComparison.OrdinalIgnoreCase);

        builder.OpenElement(0, "g");
        builder.AddAttribute(1, "class", $"led{(led.IsMarked ? " marked" : null)}{(isSelected ? " selected" : null)}");
        builder.AddAttribute(2, "onclick", EventCallback.Factory.Create<MouseEventArgs>(this, () => OnSelect.InvokeAsync(led.Id)));
        builder.AddEventStopPropagationAttribute(3, "onclick", true);

        builder.OpenElement(4, "title");
        builder.AddContent(5, led.Id);
        builder.CloseElement();

        if (!led.HasSize)
        {
            // Something has to be visible, the problem is listed
            builder.OpenElement(6, "path");
            builder.AddAttribute(7, "class", "cross");
            builder.AddAttribute(8, "d", LayoutScene.Format($"M{led.X - CROSS_SIZE},{led.Y - CROSS_SIZE} L{led.X + CROSS_SIZE},{led.Y + CROSS_SIZE} M{led.X - CROSS_SIZE},{led.Y + CROSS_SIZE} L{led.X + CROSS_SIZE},{led.Y - CROSS_SIZE}"));
            builder.CloseElement();
        }
        else
        {
            if (led.ImageUrl != null)
            {
                builder.OpenRegion(9);
                AddImage(builder, led.ImageUrl, led.X, led.Y, led.Width, led.Height);
                builder.CloseRegion();
            }

            // The box of a path is not visible otherwise, but it is what x, y, w and h describe
            if (led.Shape == Shape.Custom)
            {
                builder.OpenRegion(10);
                AddShape(builder, "box", Shape.Rectangle, null, null, led.X, led.Y, led.Width, led.Height);
                builder.CloseRegion();
            }

            builder.OpenRegion(11);
            AddShape(builder, "shape", led.Shape, led.Path, led.PathTransform, led.X, led.Y, led.Width, led.Height);
            builder.CloseRegion();
        }

        builder.CloseElement();
    }

    private static void AddShape(RenderTreeBuilder builder, string cssClass, Shape shape, string? path, string? pathTransform, float x, float y, float width, float height)
    {
        switch (shape)
        {
            case Shape.Custom when path != null:
                builder.OpenElement(0, "path");
                builder.AddAttribute(1, "class", cssClass);
                builder.AddAttribute(2, "d", path);
                builder.AddAttribute(3, "transform", pathTransform);
                builder.CloseElement();
                break;

            case Shape.Circle:
                builder.OpenElement(4, "ellipse");
                builder.AddAttribute(5, "class", cssClass);
                builder.AddAttribute(6, "cx", LayoutScene.Format(x + (width / 2)));
                builder.AddAttribute(7, "cy", LayoutScene.Format(y + (height / 2)));
                builder.AddAttribute(8, "rx", LayoutScene.Format(width / 2));
                builder.AddAttribute(9, "ry", LayoutScene.Format(height / 2));
                builder.CloseElement();
                break;

            default:
                builder.OpenElement(10, "rect");
                builder.AddAttribute(11, "class", cssClass);
                builder.AddAttribute(12, "x", LayoutScene.Format(x));
                builder.AddAttribute(13, "y", LayoutScene.Format(y));
                builder.AddAttribute(14, "width", LayoutScene.Format(width));
                builder.AddAttribute(15, "height", LayoutScene.Format(height));
                builder.CloseElement();
                break;
        }
    }

    private static void AddImage(RenderTreeBuilder builder, string url, float x, float y, float width, float height)
    {
        builder.OpenElement(0, "image");
        builder.AddAttribute(1, "href", url);
        builder.AddAttribute(2, "x", LayoutScene.Format(x));
        builder.AddAttribute(3, "y", LayoutScene.Format(y));
        builder.AddAttribute(4, "width", LayoutScene.Format(width));
        builder.AddAttribute(5, "height", LayoutScene.Format(height));
        builder.AddAttribute(6, "preserveAspectRatio", "none");
        builder.CloseElement();
    }

    private static void AddLabel(RenderTreeBuilder builder, SceneLabel label)
    {
        builder.OpenElement(0, "text");
        builder.AddAttribute(1, "class", "label");
        builder.AddAttribute(2, "font-size", LayoutScene.Format(label.Size));

        // The halo, drawn below the text by paint-order
        builder.AddAttribute(3, "stroke-width", LayoutScene.Format(label.Size * 0.25f));

        for (int i = 0; i < label.Lines.Length; i++)
        {
            builder.OpenElement(4, "tspan");
            builder.AddAttribute(5, "x", LayoutScene.Format(label.X));
            builder.AddAttribute(6, "y", LayoutScene.Format(label.Baselines[i]));
            builder.AddContent(7, label.Lines[i]);
            builder.CloseElement();
        }

        builder.CloseElement();
    }

    #endregion
}
