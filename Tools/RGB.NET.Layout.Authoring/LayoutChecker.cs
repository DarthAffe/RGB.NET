// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using RGB.NET.Core;

namespace RGB.NET.Layout.Authoring;

/// <summary>
/// Checks layout files for errors and for things that load, but are probably not intended.
/// </summary>
/// <remarks>
/// Besides load errors there are warnings for ids that are no <see cref="LedId"/>, LEDs defined more than once,
/// overlapping LEDs, LEDs outside of the device, LEDs without a size, invalid shape paths and missing images.
/// The variants are checked as they are applied, with problems reported only for the LEDs of the variant.
/// </remarks>
public static class LayoutChecker
{
    #region Methods

    /// <summary>
    /// Checks the specified layout file. Images are looked up relative to its directory.
    /// </summary>
    /// <remarks>
    /// Images with an absolute path are reported without looking them up, a layout from somebody else could use them to contact another computer.
    /// </remarks>
    /// <param name="path">The path to the layout file.</param>
    /// <returns>The layout and the problems found.</returns>
    public static LayoutCheckResult Check(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        byte[] content;
        try
        {
            content = File.ReadAllBytes(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new LayoutCheckResult(null, [new LayoutProblem(LayoutProblemSeverity.Error, ex.Message, path, 0, 0)]);
        }

        string directory = Path.GetDirectoryName(Path.GetFullPath(path)) ?? string.Empty;
        return Check(content, path, image => !Path.IsPathRooted(image) && File.Exists(Path.Combine(directory, image)));
    }

    /// <summary>
    /// Checks the specified layout.
    /// </summary>
    /// <param name="content">The content of the layout file, JSON or the deprecated XML.</param>
    /// <param name="source">The file or source name used in the problems.</param>
    /// <param name="imageExists">Checks if an image path of the layout exists. Images are not checked if <c>null</c>.</param>
    /// <returns>The layout and the problems found.</returns>
    public static LayoutCheckResult Check(ReadOnlyMemory<byte> content, string? source, Func<string, bool>? imageExists = null)
    {
        LayoutLocations locations = new();
        DeviceLayout layout;
        try
        {
            layout = DeviceLayoutSerializer.Load(content, source, locations, out _);
        }
        catch (LayoutException ex)
        {
            LayoutError error = ex.Error;
            return new LayoutCheckResult(null, [new LayoutProblem(LayoutProblemSeverity.Error, error.Message, error.Source, error.Line, error.Position)]);
        }

        return new LayoutCheckResult(layout, new Checker(layout, source, locations, imageExists).Check());
    }

    #endregion

    private sealed class Checker(DeviceLayout layout, string? source, LayoutLocations locations, Func<string, bool>? imageExists)
    {
        #region Constants

        // Smaller differences are rounding, not a mistake
        private const float TOLERANCE = 0.01f;

        // Points per side tested in the area two LEDs share, if one of them is not a rectangle
        private const int SAMPLES = 16;

        #endregion

        #region Properties & Fields

        private readonly List<LayoutProblem> _problems = [];
        private readonly Dictionary<string, ShapePath?> _paths = new(StringComparer.Ordinal);
        private readonly HashSet<string> _images = new(StringComparer.Ordinal);

        #endregion

        #region Methods

        public ImmutableArray<LayoutProblem> Check()
        {
            CheckDevice();
            CheckLeds(KeyboardLayoutType.Unknown, layout, layout.Leds);

            foreach ((KeyboardLayoutType type, LayoutVariant variant) in layout.Variants.OrderBy(x => x.Key))
                CheckLeds(type, layout.GetVariant(type), variant.Leds);

            // In the order of the file, problems without a location first
            return [.. _problems.OrderBy(x => x.Line).ThenBy(x => x.Position)];
        }

        private void CheckDevice()
        {
            if ((layout.Shape == Shape.Custom) && (layout.ShapeData != null) && (GetPath(layout.ShapeData, out string? error) == null))
                Add(LayoutProblemKind.InvalidShape, $"The shape of the device is not a valid path. {error}", GetPropertyLocation("shape"), null, KeyboardLayoutType.Unknown);

            CheckImage(layout.Image, GetPropertyLocation("image"), null, KeyboardLayoutType.Unknown);
            foreach (KeyValuePair<string, string> image in layout.Images.OrderBy(x => x.Key, StringComparer.Ordinal))
                CheckImage(image.Value, GetPropertyLocation("images"), null, KeyboardLayoutType.Unknown);

            foreach ((KeyboardLayoutType type, LayoutVariant variant) in layout.Variants.OrderBy(x => x.Key))
            {
                CheckImage(variant.Image, GetPropertyLocation(type, "image"), null, type);
                foreach (KeyValuePair<string, string> image in variant.Images.OrderBy(x => x.Key, StringComparer.Ordinal))
                    CheckImage(image.Value, GetPropertyLocation(type, "images"), null, type);
            }
        }

        // The layout is the one the LEDs are applied in, problems are only reported for the specified LEDs
        private void CheckLeds(KeyboardLayoutType variant, DeviceLayout applied, IReadOnlyList<LedLayout> leds)
        {
            string where = variant == KeyboardLayoutType.Unknown ? string.Empty : $" in the variant '{variant}'";

            HashSet<string> ids = new(StringComparer.OrdinalIgnoreCase);
            foreach (LedLayout led in leds)
            {
                (int Line, int Position) location = GetLedLocation(variant, led.Id);

                if (!ids.Add(led.Id))
                    Add(LayoutProblemKind.DuplicateLed, $"The LED '{led.Id}' is defined more than once{where}, the last definition is used.", location, led.Id, variant);

                if (!LedIdNames.TryGet(led.Id, out _))
                    Add(LayoutProblemKind.UnknownLed, $"'{led.Id}'{where} is not a LED id of this version of RGB.NET, the LED is skipped when the layout is applied.{NameSuggestions.GetHint(led.Id, LedIdNames.Names)}",
                        location, led.Id, variant);

                if ((led.Width <= 0) || (led.Height <= 0))
                    Add(LayoutProblemKind.NoSize, $"The LED '{led.Id}' has no size{where}.", location, led.Id, variant);

                if ((led.Shape == Shape.Custom) && (led.ShapeData != null) && (GetPath(led.ShapeData, out string? error) == null))
                    Add(LayoutProblemKind.InvalidShape, $"The shape of the LED '{led.Id}'{where} is not a valid path. {error}", location, led.Id, variant);

                if ((applied.Width > 0) && (applied.Height > 0)
                 && ((led.X < -TOLERANCE) || (led.Y < -TOLERANCE) || ((led.X + led.Width) > (applied.Width + TOLERANCE)) || ((led.Y + led.Height) > (applied.Height + TOLERANCE))))
                    Add(LayoutProblemKind.OutsideDevice, $"The LED '{led.Id}'{where} is outside of the device, which is {Format(applied.Width)} x {Format(applied.Height)} mm.", location, led.Id, variant);

                CheckImage(led.Image, location, led.Id, variant);
                foreach (KeyValuePair<string, string> image in led.Images.OrderBy(x => x.Key, StringComparer.Ordinal))
                    CheckImage(image.Value, location, led.Id, variant);
            }

            CheckOverlaps(variant, applied.Leds, ids, where);
        }

        private void CheckOverlaps(KeyboardLayoutType variant, IReadOnlyList<LedLayout> leds, HashSet<string> ids, string where)
        {
            for (int i = 0; i < leds.Count; i++)
            {
                LedLayout led = leds[i];
                if (!ids.Contains(led.Id)) continue;

                string? first = null;
                int others = 0;
                for (int j = 0; j < leds.Count; j++)
                {
                    // The boxes are compared first, that is the cheapest and nearly every other LED is somewhere else
                    LedLayout other = leds[j];
                    if ((i == j) || !BoxesOverlap(led, other)) continue;

                    // A LED defined twice is reported as that
                    if (string.Equals(led.Id, other.Id, StringComparison.OrdinalIgnoreCase)) continue;

                    // Two checked LEDs are reported at the later one
                    if (((j > i) && ids.Contains(other.Id)) || !ShapesOverlap(led, other)) continue;

                    if (first == null)
                        first = other.Id;
                    else
                        others++;
                }

                if (first == null) continue;

                string more = others == 0 ? string.Empty : $" and {others} other{(others == 1 ? string.Empty : "s")}";
                Add(LayoutProblemKind.Overlap, $"The LED '{led.Id}' overlaps '{first}'{more}{where}.", GetLedLocation(variant, led.Id), led.Id, variant);
            }
        }

        private static bool BoxesOverlap(LedLayout a, LedLayout b)
            => ((Math.Min(a.X + a.Width, b.X + b.Width) - Math.Max(a.X, b.X)) > TOLERANCE)
            && ((Math.Min(a.Y + a.Height, b.Y + b.Height) - Math.Max(a.Y, b.Y)) > TOLERANCE);

        // For LEDs whose boxes overlap
        private bool ShapesOverlap(LedLayout a, LedLayout b)
        {
            if ((a.Shape == Shape.Rectangle) && (b.Shape == Shape.Rectangle)) return true;

            float left = Math.Max(a.X, b.X);
            float right = Math.Min(a.X + a.Width, b.X + b.Width);
            float top = Math.Max(a.Y, b.Y);
            float bottom = Math.Min(a.Y + a.Height, b.Y + b.Height);

            // Points in the middle of a grid over the shared area, so shapes that only touch do not overlap
            for (int i = 0; i < SAMPLES; i++)
                for (int j = 0; j < SAMPLES; j++)
                {
                    double x = left + (((i + 0.5) * (right - left)) / SAMPLES);
                    double y = top + (((j + 0.5) * (bottom - top)) / SAMPLES);
                    if (IsInside(a, x, y) && IsInside(b, x, y)) return true;
                }

            return false;
        }

        // Inside by more than the tolerance, shapes that share an edge differ a bit by the rounding of their paths
        private bool IsInside(LedLayout led, double x, double y)
        {
            double dx = x - led.X;
            double dy = y - led.Y;

            switch (led.Shape)
            {
                case Shape.Circle:
                    double radiusX = led.Width / 2.0;
                    double radiusY = led.Height / 2.0;
                    double distance = Math.Sqrt(Math.Pow((dx - radiusX) / radiusX, 2) + Math.Pow((dy - radiusY) / radiusY, 2));
                    return ((1 - distance) * Math.Min(radiusX, radiusY)) > TOLERANCE;

                // An invalid path is reported on its own and counts as a rectangle
                case Shape.Custom when (led.ShapeData != null) && (GetPath(led.ShapeData, out _) is { } path):
                    return path.Contains(dx / led.Width, dy / led.Height) && (GetDistanceToEdge(path, led.Width, led.Height, dx, dy) > TOLERANCE);

                default:
                    return Math.Min(Math.Min(dx, led.Width - dx), Math.Min(dy, led.Height - dy)) > TOLERANCE;
            }
        }

        // In mm, the path is in 0 to 1 of the size
        private static double GetDistanceToEdge(ShapePath path, double width, double height, double x, double y)
        {
            double distance = double.MaxValue;
            foreach (ImmutableArray<(double X, double Y)> figure in path.Figures)
                for (int i = 0, j = figure.Length - 1; i < figure.Length; j = i++)
                {
                    double x1 = figure[j].X * width;
                    double y1 = figure[j].Y * height;
                    double edgeX = (figure[i].X * width) - x1;
                    double edgeY = (figure[i].Y * height) - y1;
                    double length = (edgeX * edgeX) + (edgeY * edgeY);
                    double t = length > 0 ? Math.Clamp((((x - x1) * edgeX) + ((y - y1) * edgeY)) / length, 0, 1) : 0;
                    distance = Math.Min(distance, Math.Sqrt(Math.Pow(x - (x1 + (t * edgeX)), 2) + Math.Pow(y - (y1 + (t * edgeY)), 2)));
                }

            return distance;
        }

        private ShapePath? GetPath(string data, out string? error)
        {
            error = null;
            if (_paths.TryGetValue(data, out ShapePath? path)) return path;

            _paths[data] = ShapePath.TryParse(data, out path, out error) ? path : null;
            return path;
        }

        // Every image is checked once, at its first use
        private void CheckImage(string? image, (int Line, int Position) location, string? led, KeyboardLayoutType variant)
        {
            if ((image == null) || (imageExists == null) || !_images.Add(image)) return;

            if (!imageExists(image))
                Add(LayoutProblemKind.MissingImage,
                    Path.IsPathRooted(image)
                        ? $"The image '{image}' has an absolute path and is not looked up. Use a path relative to the layout file."
                        : $"The image '{image}' does not exist.",
                    location, led, variant);
        }

        private (int Line, int Position) GetPropertyLocation(string name) => locations.TryGetProperty(name, out (int Line, int Position) location) ? location : (0, 0);

        private (int Line, int Position) GetPropertyLocation(KeyboardLayoutType variant, string name)
            => locations.TryGetProperty(variant, name, out (int Line, int Position) location) ? location : (0, 0);

        private (int Line, int Position) GetLedLocation(KeyboardLayoutType variant, string id)
            => locations.TryGetLed(variant, id, out (int Line, int Position) location) ? location : (0, 0);

        private void Add(LayoutProblemKind kind, string message, (int Line, int Position) location, string? led, KeyboardLayoutType variant)
            => _problems.Add(new LayoutProblem(LayoutProblemSeverity.Warning, message, source, location.Line, location.Position) { Kind = kind, Led = led, Variant = variant });

        private static string Format(float value) => value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

        #endregion
    }
}
