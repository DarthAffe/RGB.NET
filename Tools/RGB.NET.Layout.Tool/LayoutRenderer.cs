using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using RGB.NET.Core;
using SkiaSharp;

namespace RGB.NET.Layout.Tool;

/// <summary>
/// Represents the file formats a layout can be rendered to.
/// </summary>
internal enum LayoutImageFormat
{
    Png,
    Svg
}

/// <summary>
/// Represents the options of a render.
/// </summary>
internal sealed class LayoutRenderOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets the pixels per mm. Chosen from the size of the layout if <c>null</c>.
    /// </summary>
    public float? Scale { get; init; }

    /// <summary>
    /// Gets a value indicating whether the LEDs are labeled with their ids.
    /// </summary>
    public bool Labels { get; init; } = true;

    /// <summary>
    /// Gets the directory the images of the layout are relative to. No images are drawn if <c>null</c>.
    /// </summary>
    public string? ImageDirectory { get; init; }

    /// <summary>
    /// Gets the ids of the LEDs that are drawn red.
    /// </summary>
    public IReadOnlySet<string> MarkedLeds { get; init; } = ImmutableHashSet<string>.Empty;

    #endregion
}

/// <summary>
/// Represents the result of a render.
/// </summary>
/// <param name="Width">The width of the image in pixels.</param>
/// <param name="Height">The height of the image in pixels.</param>
/// <param name="Scale">The pixels per mm.</param>
/// <param name="UnreadableImages">The images of the layout that exist, but could not be read.</param>
internal sealed record LayoutRenderResult(int Width, int Height, float Scale, ImmutableArray<string> UnreadableImages);

/// <summary>
/// Draws layouts as images to look at: the device, its image, the LEDs by shape and their ids.
/// </summary>
internal static class LayoutRenderer
{
    #region Constants

    // Big enough to read a keyboard, small enough to look at it as a whole
    private const float TARGET_SIZE = 2000;
    private const float MIN_AUTO_SCALE = 2;
    private const float MAX_AUTO_SCALE = 10;

    // An image of the longest strips still fits, far larger ones would need gigabytes
    internal const int MAX_SIZE = 8192;

    private const int MARGIN = 16;

    // Font sizes in px, smaller labels cannot be read
    private const float MIN_FONT_SIZE = 5;
    private const float READABLE_FONT_SIZE = 9;
    private const float MAX_FONT_SIZE = 12;

    // The largest label in mm, like the legend of a key
    private const float MAX_LABEL_SIZE = 3.5f;
    private const float LINE_HEIGHT = 1.15f;

    private static readonly SKColor BACKGROUND = new(0xFF, 0xFF, 0xFF);
    private static readonly SKColor DEVICE_FILL = new(0xEC, 0xEC, 0xEC);
    private static readonly SKColor DEVICE_STROKE = new(0x80, 0x80, 0x80);
    private static readonly SKColor LED_FILL = new(0x3B, 0x82, 0xF6, 0x38);
    private static readonly SKColor LED_STROKE = new(0x1D, 0x4E, 0xD8);
    private static readonly SKColor LED_BOX = new(0x1D, 0x4E, 0xD8, 0x60);
    private static readonly SKColor MARKED_FILL = new(0xEF, 0x44, 0x44, 0x60);
    private static readonly SKColor MARKED_STROKE = new(0xDC, 0x26, 0x26);
    private static readonly SKColor LABEL = new(0x11, 0x18, 0x27);
    private static readonly SKColor LABEL_HALO = new(0xFF, 0xFF, 0xFF, 0xC0);

    private static readonly Lazy<SKTypeface> TYPEFACE = new(LoadTypeface);

    #endregion

    #region Methods

    /// <summary>
    /// Gets the scale used if none is specified.
    /// </summary>
    /// <param name="layout">The layout to render.</param>
    /// <returns>The pixels per mm.</returns>
    public static float GetScale(DeviceLayout layout)
    {
        SKRect bounds = GetBounds(layout);
        float longest = Math.Max(bounds.Width, bounds.Height);
        float scale = Math.Clamp(TARGET_SIZE / longest, MIN_AUTO_SCALE, MAX_AUTO_SCALE);

        // Very long devices get smaller instead of too large, a pixel less for rounding
        return Math.Min(scale, (MAX_SIZE - (2 * MARGIN) - 1) / longest);
    }

    /// <summary>
    /// Gets the size of the image in pixels.
    /// </summary>
    /// <param name="layout">The layout to render.</param>
    /// <param name="scale">The pixels per mm.</param>
    /// <returns>The width and height.</returns>
    public static (int Width, int Height) GetSize(DeviceLayout layout, float scale)
    {
        SKRect bounds = GetBounds(layout);
        return ((int)Math.Ceiling((bounds.Width * scale) + (2 * MARGIN)), (int)Math.Ceiling((bounds.Height * scale) + (2 * MARGIN)));
    }

    /// <summary>
    /// Renders the layout.
    /// </summary>
    /// <param name="layout">The layout to render, with the variant already applied.</param>
    /// <param name="stream">The stream to write the image to.</param>
    /// <param name="format">The format of the image.</param>
    /// <param name="options">The options of the render.</param>
    /// <returns>The size and scale of the image.</returns>
    /// <exception cref="ArgumentException">The image would be larger than <see cref="MAX_SIZE"/> pixels.</exception>
    public static LayoutRenderResult Render(DeviceLayout layout, Stream stream, LayoutImageFormat format, LayoutRenderOptions options)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);

        float scale = options.Scale ?? GetScale(layout);
        (int width, int height) = GetSize(layout, scale);
        if ((width > MAX_SIZE) || (height > MAX_SIZE))
            throw new ArgumentException($"The image would be {width} x {height} px, which is more than {MAX_SIZE} px. Use a smaller scale.", nameof(options));

        using ImageCache images = new(options.ImageDirectory);
        if (format == LayoutImageFormat.Svg)
        {
            using (SKCanvas canvas = SKSvgCanvas.Create(new SKRect(0, 0, width, height), stream))
                Draw(canvas, layout, scale, options, images);
        }
        else
        {
            using SKSurface surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul))
                                   ?? throw new ArgumentException($"An image of {width} x {height} px cannot be created.", nameof(options));
            Draw(surface.Canvas, layout, scale, options, images);

            using SKImage image = surface.Snapshot();
            using SKData data = image.Encode(SKEncodedImageFormat.Png, 100);
            data.SaveTo(stream);
        }

        return new LayoutRenderResult(width, height, scale, images.Unreadable);
    }

    private static void Draw(SKCanvas canvas, DeviceLayout layout, float scale, LayoutRenderOptions options, ImageCache images)
    {
        canvas.Clear(BACKGROUND);

        // Everything below is drawn in mm
        SKRect bounds = GetBounds(layout);
        canvas.Translate(MARGIN, MARGIN);
        canvas.Scale(scale);
        canvas.Translate(-bounds.Left, -bounds.Top);

        float pixel = 1 / scale;
        using SKPaint fill = new() { IsAntialias = true, Style = SKPaintStyle.Fill };
        using SKPaint stroke = new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = pixel };
        using SKPaint imagePaint = new() { IsAntialias = true };
        using SKPathEffect dash = SKPathEffect.CreateDash([pixel * 4, pixel * 4], 0);
        using SKPaint boxStroke = new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = pixel, Color = LED_BOX, PathEffect = dash };

        if ((layout.Width > 0) && (layout.Height > 0))
        {
            SKRect device = new(0, 0, layout.Width, layout.Height);
            using SKPath shape = CreateShape(layout.Shape, layout.ShapeData, device);

            fill.Color = DEVICE_FILL;
            canvas.DrawPath(shape, fill);

            if (images.Get(layout.Image) is { } image)
                canvas.DrawImage(image, device, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), imagePaint);

            stroke.Color = DEVICE_STROKE;
            canvas.DrawPath(shape, stroke);
        }

        foreach (LedLayout led in layout.Leds)
        {
            bool isMarked = options.MarkedLeds.Contains(led.Id);
            if ((led.Width <= 0) || (led.Height <= 0))
            {
                // Something has to be visible, the problem is in the output
                DrawCross(canvas, led.X, led.Y, 1.5f, pixel * 2);
                continue;
            }

            SKRect box = new(led.X, led.Y, led.X + led.Width, led.Y + led.Height);
            using SKPath shape = CreateShape(led.Shape, led.ShapeData, box);

            if (images.Get(led.Image) is { } image)
                canvas.DrawImage(image, box, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), imagePaint);

            // The box of a path is not visible otherwise, but it is what x, y, w and h describe
            if (led.Shape == Shape.Custom)
                canvas.DrawRect(box, boxStroke);

            fill.Color = isMarked ? MARKED_FILL : LED_FILL;
            canvas.DrawPath(shape, fill);
            stroke.Color = isMarked ? MARKED_STROKE : LED_STROKE;
            canvas.DrawPath(shape, stroke);
        }

        // Labels go on top, so no neighbour covers them
        if (options.Labels)
            foreach (LedLayout led in layout.Leds.Where(x => (x.Width > 0) && (x.Height > 0)))
                DrawLabel(canvas, led, scale);
    }

    private static void DrawCross(SKCanvas canvas, float x, float y, float size, float width)
    {
        using SKPaint paint = new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = width, Color = MARKED_STROKE };
        canvas.DrawLine(x - size, y - size, x + size, y + size, paint);
        canvas.DrawLine(x - size, y + size, x + size, y - size, paint);
    }

    private static void DrawLabel(SKCanvas canvas, LedLayout led, float scale)
    {
        using SKFont font = new(TYPEFACE.Value, 100) { Subpixel = true, LinearMetrics = true, Hinting = SKFontHinting.None };

        // The first label that can be read, otherwise the largest one
        float maxSize = Math.Max(MAX_LABEL_SIZE, MAX_FONT_SIZE / scale);
        string[]? best = null;
        float bestSize = 0;
        foreach (string[] lines in GetLabels(led.Id))
        {
            float widest = lines.Max(x => font.MeasureText(x)) / 100;
            float size = Math.Min(maxSize, Math.Min((led.Width * 0.88f) / widest, (led.Height * 0.8f) / (lines.Length * LINE_HEIGHT)));
            if (size > bestSize)
            {
                best = lines;
                bestSize = size;
            }

            if ((size * scale) >= READABLE_FONT_SIZE) break;
        }

        if ((best == null) || ((bestSize * scale) < MIN_FONT_SIZE)) return;

        font.Size = bestSize;
        float capHeight = font.Metrics.CapHeight;
        float lineHeight = bestSize * LINE_HEIGHT;
        float centerX = led.X + (led.Width / 2);
        float top = (led.Y + (led.Height / 2)) - ((best.Length * lineHeight) / 2);

        using SKPathBuilder builder = new();
        for (int i = 0; i < best.Length; i++)
        {
            float baseline = top + (i * lineHeight) + ((lineHeight + capHeight) / 2);
            using SKPath line = font.GetTextPath(best[i], new SKPoint(centerX - (font.MeasureText(best[i]) / 2), baseline));
            builder.AddPath(line);
        }

        using SKPath text = builder.Detach();

        // As paths, so the SVG looks the same without the font
        using SKPaint halo = new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = bestSize * 0.25f, StrokeJoin = SKStrokeJoin.Round, Color = LABEL_HALO };
        using SKPaint paint = new() { IsAntialias = true, Style = SKPaintStyle.Fill, Color = LABEL };
        canvas.DrawPath(text, halo);
        canvas.DrawPath(text, paint);
    }

    /// <summary>
    /// Gets the labels to try for a LED, from the longest to the shortest.
    /// </summary>
    /// <param name="id">The id of the LED.</param>
    /// <returns>The labels, each as its lines.</returns>
    internal static IEnumerable<string[]> GetLabels(string id)
    {
        // "Keyboard_Escape" is "Escape", the device type is known
        int separator = id.IndexOf('_');
        string name = (separator >= 0) && (separator < (id.Length - 1)) ? id[(separator + 1)..] : id;
        yield return [name];

        // Split at the word that gives the shortest lines, "GraveAccent" "AndTilde"
        int split = -1;
        for (int i = 1; i < name.Length; i++)
            if ((char.IsUpper(name[i]) && !char.IsUpper(name[i - 1])) || (char.IsDigit(name[i]) && !char.IsDigit(name[i - 1])))
                if ((split < 0) || (Math.Max(i, name.Length - i) < Math.Max(split, name.Length - split)))
                    split = i;

        if (split > 0)
            yield return [name[..split], name[split..]];

        // Only the number of numbered ids like "LedStripe12", a keyboard has keys that are only numbers
        int digits = name.Length;
        while ((digits > 0) && char.IsDigit(name[digits - 1])) digits--;
        if ((separator < 0) && (digits > 0) && (digits < name.Length))
            yield return [name[digits..]];
    }

    private static SKPath CreateShape(Shape shape, string? data, SKRect box)
    {
        if ((shape == Shape.Custom) && (data != null) && (SKPath.ParseSvgPathData(data) is { } path))
        {
            // The path is in 0..1 of the box, like the checks fill it even-odd
            path.Transform(SKMatrix.CreateScaleTranslation(box.Width, box.Height, box.Left, box.Top));
            path.FillType = SKPathFillType.EvenOdd;
            return path;
        }

        using SKPathBuilder builder = new();
        if (shape == Shape.Circle)
            builder.AddOval(box);
        else
            builder.AddRect(box);

        return builder.Detach();
    }

    // The device and every LED, in mm
    private static SKRect GetBounds(DeviceLayout layout)
    {
        float left = 0, top = 0;
        float right = Math.Max(layout.Width, 0), bottom = Math.Max(layout.Height, 0);
        foreach (LedLayout led in layout.Leds)
        {
            left = Math.Min(left, led.X);
            top = Math.Min(top, led.Y);
            right = Math.Max(right, led.X + Math.Max(led.Width, 0));
            bottom = Math.Max(bottom, led.Y + Math.Max(led.Height, 0));
        }

        // Nothing to draw is still an image
        return new SKRect(left, top, Math.Max(right, left + 1), Math.Max(bottom, top + 1));
    }

    private static SKTypeface LoadTypeface()
    {
        using Stream stream = typeof(LayoutRenderer).Assembly.GetManifestResourceStream("RobotoCondensed-Medium.ttf")
                           ?? throw new InvalidOperationException("The font of the labels is missing.");
        using MemoryStream buffer = new();
        stream.CopyTo(buffer);

        using SKData data = SKData.CreateCopy(buffer.ToArray());
        return SKTypeface.FromData(data) ?? throw new InvalidOperationException("The font of the labels cannot be read.");
    }

    #endregion

    // Every image is read once, missing ones are reported by the checks
    private sealed class ImageCache(string? directory) : IDisposable
    {
        #region Properties & Fields

        private readonly Dictionary<string, SKImage?> _images = new(StringComparer.Ordinal);
        private readonly List<string> _unreadable = [];

        public ImmutableArray<string> Unreadable => [.. _unreadable];

        #endregion

        #region Methods

        public SKImage? Get(string? path)
        {
            if ((path == null) || (directory == null)) return null;
            if (_images.TryGetValue(path, out SKImage? image)) return image;

            string file = Path.Combine(directory, path);
            if (File.Exists(file))
            {
                try
                {
                    image = SKImage.FromEncodedData(File.ReadAllBytes(file));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    image = null;
                }

                if (image == null)
                    _unreadable.Add(path);
            }

            _images[path] = image;
            return image;
        }

        public void Dispose()
        {
            foreach (SKImage? image in _images.Values)
                image?.Dispose();
        }

        #endregion
    }
}
