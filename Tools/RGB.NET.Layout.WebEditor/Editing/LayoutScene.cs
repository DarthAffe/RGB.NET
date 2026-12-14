using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using RGB.NET.Core;
using RGB.NET.Layout.Authoring;

namespace RGB.NET.Layout.WebEditor.Editing;

/// <summary>
/// Represents the label of a LED.
/// </summary>
/// <param name="Lines">The lines of the label.</param>
/// <param name="Size">The font size in mm.</param>
/// <param name="X">The horizontal middle of the lines in mm.</param>
/// <param name="Baselines">The baseline of each line in mm.</param>
public sealed record SceneLabel(ImmutableArray<string> Lines, float Size, float X, ImmutableArray<float> Baselines);

/// <summary>
/// Represents a LED as it is drawn.
/// </summary>
/// <param name="Id">The id of the LED.</param>
/// <param name="X">The left of the LED in mm.</param>
/// <param name="Y">The top of the LED in mm.</param>
/// <param name="Width">The width of the LED in mm.</param>
/// <param name="Height">The height of the LED in mm.</param>
/// <param name="Shape">The shape, <see cref="Shape.Custom"/> only with a valid <paramref name="Path"/>.</param>
/// <param name="Path">The SVG path in 0..1 of the LED, if the shape is <see cref="Shape.Custom"/>.</param>
/// <param name="ImageUrl">The URL of the image of the LED, <c>null</c> if it has none or it is not opened.</param>
/// <param name="IsMarked">A value indicating whether the LED has a problem.</param>
/// <param name="Label">The label, <c>null</c> if the LED is too small for one.</param>
public sealed record SceneLed(string Id, float X, float Y, float Width, float Height, Shape Shape, string? Path, string? ImageUrl, bool IsMarked, SceneLabel? Label)
{
    /// <summary>
    /// Gets a value indicating whether the LED has a width and a height.
    /// </summary>
    public bool HasSize => (Width > 0) && (Height > 0);

    /// <summary>
    /// Gets the SVG transform that puts the path into the LED.
    /// </summary>
    public string PathTransform => LayoutScene.Format($"matrix({Width} 0 0 {Height} {X} {Y})");
}

/// <summary>
/// Represents what is drawn of a layout: the device, its image and the LEDs with their labels.
/// </summary>
public sealed class LayoutScene
{
    #region Constants

    // The largest label in mm, like the legend of a key
    private const float MAX_LABEL_SIZE = 3.5f;

    // The first label of a LED this large is taken, a longer one reads better than a larger one
    private const float READABLE_LABEL_SIZE = 2;
    private const float MIN_LABEL_SIZE = 0.4f;
    private const float LINE_HEIGHT = 1.15f;

    // Roboto Condensed Medium, the font of the labels: the height of capitals and the advance of the printable ASCII characters in em
    private const float CAP_HEIGHT = 0.711f;
    private const float DEFAULT_ADVANCE = 0.55f;

    private static readonly float[] ADVANCES =
    [
        0.230f, 0.254f, 0.320f, 0.537f, 0.500f, 0.636f, 0.562f, 0.168f, 0.319f, 0.321f, 0.443f, 0.485f, 0.223f, 0.309f, 0.278f, 0.350f,
        0.500f, 0.500f, 0.500f, 0.500f, 0.500f, 0.500f, 0.500f, 0.500f, 0.500f, 0.500f, 0.255f, 0.230f, 0.446f, 0.492f, 0.457f, 0.436f,
        0.768f, 0.588f, 0.554f, 0.569f, 0.568f, 0.494f, 0.479f, 0.588f, 0.617f, 0.261f, 0.487f, 0.550f, 0.477f, 0.757f, 0.616f, 0.603f,
        0.562f, 0.603f, 0.543f, 0.530f, 0.533f, 0.567f, 0.570f, 0.755f, 0.556f, 0.535f, 0.527f, 0.257f, 0.376f, 0.257f, 0.382f, 0.402f,
        0.321f, 0.475f, 0.494f, 0.461f, 0.496f, 0.474f, 0.322f, 0.499f, 0.488f, 0.242f, 0.236f, 0.465f, 0.242f, 0.747f, 0.489f, 0.500f,
        0.494f, 0.499f, 0.319f, 0.455f, 0.302f, 0.488f, 0.439f, 0.641f, 0.446f, 0.432f, 0.446f, 0.302f, 0.249f, 0.302f, 0.572f
    ];

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the area of the device and every LED in mm.
    /// </summary>
    public Rectangle Bounds { get; }

    /// <summary>
    /// Gets the width of the device in mm, 0 if it has none.
    /// </summary>
    public float Width { get; }

    /// <summary>
    /// Gets the height of the device in mm, 0 if it has none.
    /// </summary>
    public float Height { get; }

    /// <summary>
    /// Gets the shape of the device, <see cref="Shape.Custom"/> only with a valid <see cref="Path"/>.
    /// </summary>
    public Shape Shape { get; }

    /// <summary>
    /// Gets the SVG path of the device in 0..1 of its size, if the shape is <see cref="Shape.Custom"/>.
    /// </summary>
    public string? Path { get; }

    /// <summary>
    /// Gets the URL of the image of the device, <c>null</c> if it has none or it is not opened.
    /// </summary>
    public string? ImageUrl { get; }

    /// <summary>
    /// Gets the LEDs in the order they are drawn.
    /// </summary>
    public ImmutableArray<SceneLed> Leds { get; }

    /// <summary>
    /// Gets a value indicating whether the device has a width and a height.
    /// </summary>
    public bool HasSize => (Width > 0) && (Height > 0);

    /// <summary>
    /// Gets the SVG transform that puts the path into the device.
    /// </summary>
    public string PathTransform => Format($"matrix({Width} 0 0 {Height} 0 0)");

    #endregion

    #region Constructors

    private LayoutScene(Rectangle bounds, float width, float height, Shape shape, string? path, string? imageUrl, ImmutableArray<SceneLed> leds)
    {
        Bounds = bounds;
        Width = width;
        Height = height;
        Shape = shape;
        Path = path;
        ImageUrl = imageUrl;
        Leds = leds;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Creates the scene of a layout.
    /// </summary>
    /// <param name="layout">The layout, with the variant already applied.</param>
    /// <param name="markedLeds">The ids of the LEDs that have a problem.</param>
    /// <param name="images">The opened images.</param>
    /// <param name="imageSet">The key of the images to show, like "DE". <c>null</c> for the default images.</param>
    /// <returns>The scene.</returns>
    public static LayoutScene Create(DeviceLayout layout, IReadOnlySet<string> markedLeds, ImageLibrary images, string? imageSet = null)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(markedLeds);
        ArgumentNullException.ThrowIfNull(images);

        (Shape shape, string? path) = GetShape(layout.Shape, layout.ShapeData);
        ImmutableArray<SceneLed> leds = [.. layout.Leds.Select(led =>
        {
            (Shape ledShape, string? ledPath) = GetShape(led.Shape, led.ShapeData);
            return new SceneLed(led.Id, led.X, led.Y, led.Width, led.Height, ledShape, ledPath, images.Resolve(GetImage(led.Image, led.Images, imageSet)),
                                markedLeds.Contains(led.Id), CreateLabel(led));
        })];

        return new LayoutScene(LayoutDrawing.GetBounds(layout), Math.Max(layout.Width, 0), Math.Max(layout.Height, 0), shape, path,
                               images.Resolve(GetImage(layout.Image, layout.Images, imageSet)), leds);
    }

    /// <summary>
    /// Formats a text for SVG, numbers with a '.' and at most four decimals.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The formatted text.</returns>
    public static string Format(FormattableString text)
    {
        ArgumentNullException.ThrowIfNull(text);

        object?[] arguments = text.GetArguments();
        for (int i = 0; i < arguments.Length; i++)
            if (arguments[i] is float or double)
                arguments[i] = ((IFormattable)arguments[i]!).ToString("0.####", CultureInfo.InvariantCulture);

        return string.Format(CultureInfo.InvariantCulture, text.Format, arguments);
    }

    /// <summary>
    /// Formats a number for SVG, with a '.' and at most four decimals.
    /// </summary>
    /// <param name="value">The number.</param>
    /// <returns>The formatted number.</returns>
    public static string Format(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);

    /// <summary>
    /// Measures the width of a text in the font of the labels.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The width in em.</returns>
    internal static float Measure(string text)
    {
        float width = 0;
        foreach (char c in text)
            width += (c is >= ' ' and <= '~') ? ADVANCES[c - ' '] : DEFAULT_ADVANCE;

        return width;
    }

    internal static SceneLabel? CreateLabel(LedLayout led)
    {
        if ((led.Width <= 0) || (led.Height <= 0)) return null;

        // The first label that can be read, otherwise the largest one
        string[]? best = null;
        float bestSize = 0;
        foreach (string[] lines in LayoutDrawing.GetLabels(led.Id))
        {
            float widest = lines.Max(Measure);
            float size = Math.Min(MAX_LABEL_SIZE, Math.Min((led.Width * 0.88f) / Math.Max(widest, 0.01f), (led.Height * 0.8f) / (lines.Length * LINE_HEIGHT)));
            if (size > bestSize)
            {
                best = lines;
                bestSize = size;
            }

            if (size >= READABLE_LABEL_SIZE) break;
        }

        if ((best == null) || (bestSize < MIN_LABEL_SIZE)) return null;

        float lineHeight = bestSize * LINE_HEIGHT;
        float top = (led.Y + (led.Height / 2)) - ((best.Length * lineHeight) / 2);
        ImmutableArray<float> baselines = [.. Enumerable.Range(0, best.Length).Select(i => top + (i * lineHeight) + ((lineHeight + (CAP_HEIGHT * bestSize)) / 2))];
        return new SceneLabel([.. best], bestSize, led.X + (led.Width / 2), baselines);
    }

    // Invalid paths are drawn as rectangles, the checks report them
    private static (Shape Shape, string? Path) GetShape(Shape shape, string? data)
    {
        if (shape != Shape.Custom) return (shape, null);

        return (data != null) && ShapePath.TryParse(data, out _, out _) ? (Shape.Custom, data) : (Shape.Rectangle, null);
    }

    private static string? GetImage(string? image, ImmutableDictionary<string, string> images, string? imageSet)
        => (imageSet != null) && images.TryGetValue(imageSet, out string? setImage) ? setImage : image;

    #endregion
}
