// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using RGB.NET.Core;
using RGB.NET.Layout.Authoring.Kle;

namespace RGB.NET.Layout.Authoring;

/// <summary>
/// Represents the options of a <see cref="KleImporter"/>.
/// </summary>
public sealed class KleImportOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets the vendor of the device.
    /// </summary>
    public string? Vendor { get; init; }

    /// <summary>
    /// Gets the model of the device, it is the name of the layout if the KLE file has none.
    /// </summary>
    public string? Model { get; init; }

    /// <summary>
    /// Gets LED ids for legends, used before the known legends.
    /// </summary>
    /// <remarks>
    /// A legend is compared by its words, ignoring the case and the order, so "Caps Lock" is the same as "lock\ncaps".
    /// </remarks>
    public IReadOnlyDictionary<string, string> Map { get; init; } = ImmutableDictionary<string, string>.Empty;

    #endregion
}

/// <summary>
/// Represents the result of a <see cref="KleImporter"/>.
/// </summary>
/// <param name="Layout">The layout, <c>null</c> if the file could not be read.</param>
/// <param name="Problems">The errors and what was not taken over as it is.</param>
public sealed record KleImportResult(DeviceLayout? Layout, ImmutableArray<LayoutProblem> Problems)
{
    /// <summary>
    /// Gets a value indicating whether the file could not be imported.
    /// </summary>
    public bool HasErrors => Problems.Any(x => x.Severity == LayoutProblemSeverity.Error);
}

/// <summary>
/// Imports keyboards from keyboard-layout-editor.com (KLE), the downloaded JSON or the raw data.
/// </summary>
/// <remarks>
/// <para>The keys become LEDs with 1u = 19.05 mm. Keys with a second rectangle like the ISO enter get a shape. Rotated keys are placed unrotated, decals are skipped.</para>
/// <para>
/// The legends are mapped to LED ids. A legend that is a LED id is that LED. Unknown legends become Keyboard_Custom LEDs with a warning.
/// Legends of more than one key like Shift are given from left to right.
/// </para>
/// </remarks>
public static class KleImporter
{
    #region Constants

    /// <summary>
    /// The size of a key in mm.
    /// </summary>
    public const float UNIT = 19.05f;

    // Smaller differences are rounding
    private const double TOLERANCE = 0.001;

    // An empty key this wide is the space bar
    private const double MIN_SPACE_WIDTH = 3;

    #endregion

    #region Methods

    /// <summary>
    /// Imports a keyboard.
    /// </summary>
    /// <param name="text">The content of the KLE file.</param>
    /// <param name="source">The file or source name used in the problems.</param>
    /// <param name="options">The options, the defaults if <c>null</c>.</param>
    /// <returns>The layout and the problems.</returns>
    public static KleImportResult Import(string text, string? source, KleImportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        options ??= new KleImportOptions();

        List<LayoutProblem> problems = [];
        Dictionary<string, string> map = new(StringComparer.Ordinal);
        foreach ((string legend, string id) in options.Map)
        {
            if (LedIdNames.TryGetName(id, out string? name))
                map[KleLegends.Normalize(legend)] = name;
            else
                problems.Add(new LayoutProblem(LayoutProblemSeverity.Error, $"The map has '{id}' for '{legend}', which is not a LED id.{NameSuggestions.GetHint(id, LedIdNames.Names)}", source, 0, 0));
        }

        if (problems.Count > 0) return new KleImportResult(null, [.. problems]);

        KleObject? metadata;
        List<Key> keys;
        try
        {
            (metadata, keys) = ReadKeys(KleReader.Read(text));
        }
        catch (KleFormatException ex)
        {
            return new KleImportResult(null, [new LayoutProblem(LayoutProblemSeverity.Error, ex.Message, source, ex.Line, ex.Position)]);
        }

        if (keys.Count == 0)
            return new KleImportResult(null, [new LayoutProblem(LayoutProblemSeverity.Error, "The file has no keys.", source, 0, 0)]);

        AddRotationWarnings(keys, source, problems);
        AssignIds(keys, map, source, problems);

        // Keys can be left or above of the first one, rarely, the positions are moved then
        float left = Math.Min(0, keys.Min(x => x.X));
        float top = Math.Min(0, keys.Min(x => x.Y));

        ImmutableArray<LedLayout>.Builder leds = ImmutableArray.CreateBuilder<LedLayout>(keys.Count);
        foreach (Key key in keys.Where(x => x.Id != null))
            leds.Add(new LedLayout
            {
                Id = key.Id!,
                X = key.X - left,
                Y = key.Y - top,
                Width = key.Width,
                Height = key.Height,
                Shape = key.ShapeData == null ? Shape.Rectangle : Shape.Custom,
                ShapeData = key.ShapeData
            });

        DeviceLayout layout = new()
        {
            Name = GetString(metadata, "name") ?? options.Model,
            Author = GetString(metadata, "author"),
            Vendor = options.Vendor,
            Model = options.Model,
            Type = RGBDeviceType.Keyboard,
            Width = ToMm(keys.Max(x => x.Right) - Math.Min(0, keys.Min(x => x.Left))),
            Height = ToMm(keys.Max(x => x.Bottom) - Math.Min(0, keys.Min(x => x.Top))),
            Leds = leds.ToImmutable()
        };

        return new KleImportResult(layout, [.. problems.OrderBy(x => x.Line).ThenBy(x => x.Position)]);
    }

    /// <summary>
    /// Checks if a text looks like KLE data: an array of rows, the downloaded JSON, or rows separated by commas, the raw data.
    /// </summary>
    /// <param name="text">The text to check.</param>
    /// <returns><c>true</c> if the text starts like KLE data; otherwise, <c>false</c>.</returns>
    public static bool IsKle(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        try
        {
            ImmutableArray<KleValue> values = KleReader.Read(text);
            return GetRows(values, out _).Count > 0;
        }
        catch (KleFormatException)
        {
            return false;
        }
    }

    #region Reading

    private static (KleObject? Metadata, List<Key> Keys) ReadKeys(ImmutableArray<KleValue> values)
    {
        List<KleArray> rows = GetRows(values, out KleObject? metadata);
        if (rows.Count == 0) throw new KleFormatException("Expected rows of keys like [\"Esc\", \"F1\"].", values[0].Line, values[0].Position);

        List<Key> keys = [];

        // Like the serializer of KLE: properties apply to the next key, x, y, rotation and decal reset as there
        double x = 0, y = 0, width = 1, height = 1, x2 = 0, y2 = 0, width2 = 0, height2 = 0;

        // The position in mm, summed up like a row of the JSON format, so the writer finds the rows again.
        // A run of keys the writer can make a row of starts at its own position, so it starts at a value in units as well.
        float position = 0;
        Key? previous = null;
        double rotation = 0, rotationX = 0, rotationY = 0;
        bool decal = false;

        foreach (KleArray row in rows)
        {
            foreach (KleValue item in row.Items)
            {
                switch (item)
                {
                    case KleString legend:
                        if (!decal)
                        {
                            Key key = new(legend, x, y, width, height, x + x2, y + y2, width2 == 0 ? width : width2, height2 == 0 ? height : height2, rotation, rotationX, rotationY);
                            if ((previous == null) || !key.Continues(previous))
                                position = ToMm(x);

                            key.Place(position);
                            keys.Add(key);
                            previous = key;
                        }

                        x += width;
                        position += ToMm(width);
                        width = height = 1;
                        x2 = y2 = width2 = height2 = 0;
                        decal = false;
                        break;

                    case KleObject properties:
                        Dictionary<string, KleValue> defined = new(StringComparer.Ordinal);
                        foreach ((string name, KleValue value) in properties.Properties)
                            defined[name] = value;

                        if (defined.TryGetValue("r", out KleValue? r)) rotation = GetNumber(r);
                        if (defined.TryGetValue("rx", out KleValue? rx))
                        {
                            rotationX = GetNumber(rx);
                            (x, y) = (rotationX, rotationY);
                            previous = null;
                        }

                        if (defined.TryGetValue("ry", out KleValue? ry))
                        {
                            rotationY = GetNumber(ry);
                            (x, y) = (rotationX, rotationY);
                            previous = null;
                        }

                        if (defined.TryGetValue("x", out KleValue? offsetX))
                        {
                            x += GetNumber(offsetX);
                            position += ToMm(GetNumber(offsetX));
                        }

                        if (defined.TryGetValue("y", out KleValue? offsetY)) y += GetNumber(offsetY);
                        if (defined.TryGetValue("w", out KleValue? w)) width = width2 = GetSize(w);
                        if (defined.TryGetValue("h", out KleValue? h)) height = height2 = GetSize(h);
                        if (defined.TryGetValue("x2", out KleValue? secondX)) x2 = GetNumber(secondX);
                        if (defined.TryGetValue("y2", out KleValue? secondY)) y2 = GetNumber(secondY);
                        if (defined.TryGetValue("w2", out KleValue? w2)) width2 = GetSize(w2);
                        if (defined.TryGetValue("h2", out KleValue? h2)) height2 = GetSize(h2);
                        if (defined.TryGetValue("d", out KleValue? d)) decal = d is KleLiteral { Value: true };
                        break;

                    default:
                        throw new KleFormatException("Expected a key legend or an object with properties of the next key.", item.Line, item.Position);
                }
            }

            y++;
            x = rotationX;
            previous = null;
        }

        return (metadata, keys);
    }

    // The downloaded JSON is one array with the metadata and the rows, the raw data the metadata and the rows separated by commas
    private static List<KleArray> GetRows(ImmutableArray<KleValue> values, out KleObject? metadata)
    {
        ImmutableArray<KleValue> items = values;
        if ((values.Length == 1) && (values[0] is KleArray array) && array.Items.Any(x => x is KleArray) && array.Items.All(x => x is KleArray or KleObject))
            items = array.Items;

        metadata = items.FirstOrDefault() as KleObject;
        List<KleArray> rows = [];
        foreach (KleValue item in items.Skip(metadata == null ? 0 : 1))
            rows.Add(item as KleArray ?? throw new KleFormatException("Expected a row of keys, the properties of the keyboard can only be first.", item.Line, item.Position));

        return rows;
    }

    private static double GetNumber(KleValue value)
        => value is KleNumber number ? number.Value : throw new KleFormatException("Expected a number.", value.Line, value.Position);

    private static double GetSize(KleValue value)
    {
        double size = GetNumber(value);
        return size > 0 ? size : throw new KleFormatException("Expected a size larger than 0.", value.Line, value.Position);
    }

    private static string? GetString(KleObject? metadata, string name)
        => metadata?.Properties.Where(x => x.Key == name).Select(x => x.Value).OfType<KleString>().Select(x => x.Value).FirstOrDefault(x => x.Length > 0);

    #endregion

    #region Ids

    private static void AssignIds(List<Key> keys, Dictionary<string, string> map, string? source, List<LayoutProblem> problems)
    {
        HashSet<string> used = new(StringComparer.OrdinalIgnoreCase);
        foreach (Key key in keys)
        {
            key.Candidates = KleLegends.GetIds(key.Legend.Value, map);
            if ((key.Candidates.Length == 0) && (KleLegends.Normalize(key.Legend.Value).Length == 0) && ((key.Right - key.Left) >= MIN_SPACE_WIDTH))
                key.Candidates = ["Keyboard_Space"];
        }

        // Clear legends first, so "5" on the numpad does not take Keyboard_5 from "%\n5"
        foreach (Key key in keys.Where(x => x.Candidates.Length == 1))
            if (used.Add(key.Candidates[0]))
                key.Id = key.Candidates[0];
            else
                key.Duplicate = key.Candidates[0];

        // Then left to right, like left and right shift
        foreach (Key key in keys.Where(x => x.Candidates.Length > 1).OrderBy(x => x.Left).ThenBy(x => x.Top))
        {
            key.Id = key.Candidates.FirstOrDefault(x => !used.Contains(x));
            if (key.Id != null)
                used.Add(key.Id);
            else
                key.Duplicate = key.Candidates[0];
        }

        // On ISO keyboards "|\" is next to the left shift
        Key? leftShift = keys.FirstOrDefault(x => x.Id == "Keyboard_LeftShift");
        Key? backslash = keys.FirstOrDefault(x => x.Id == "Keyboard_Backslash");
        if ((leftShift != null) && (backslash != null) && !used.Contains("Keyboard_NonUsBackslash")
         && (Math.Abs(backslash.Top - leftShift.Top) < TOLERANCE) && (Math.Abs(backslash.Left - leftShift.Right) < TOLERANCE))
        {
            used.Remove(backslash.Id!);
            used.Add("Keyboard_NonUsBackslash");
            backslash.Id = "Keyboard_NonUsBackslash";
        }

        int custom = 1;
        foreach (Key key in keys.Where(x => x.Id == null))
        {
            while (used.Contains($"Keyboard_Custom{custom}")) custom++;
            string? id = LedIdNames.TryGetName($"Keyboard_Custom{custom}", out string? name) ? name : null;
            string[] parts = [.. KleLegends.GetParts(key.Legend.Value)];
            string legend = parts.Length == 0 ? "without legend" : $"'{string.Join(' ', parts)}'";

            string message = id == null ? $"The key {legend} is skipped, there are no more Keyboard_Custom ids."
                           : key.Duplicate != null ? $"The key {legend} is {key.Duplicate} like another key, it is {id}."
                           : parts.Length == 0 ? $"The key without legend is {id}. Use a LED id as legend."
                           : $"The key {legend} has no known legend, it is {id}. Use a LED id as legend or map the legend to one.";
            problems.Add(new LayoutProblem(LayoutProblemSeverity.Warning, message, source, key.Legend.Line, key.Legend.Position) { Kind = LayoutProblemKind.Import, Led = id });

            if (id == null) continue;

            used.Add(id);
            key.Id = id;
        }
    }

    private static void AddRotationWarnings(List<Key> keys, string? source, List<LayoutProblem> problems)
    {
        foreach (IGrouping<(double, double, double), Key> rotated in keys.Where(x => x.Rotation != 0).GroupBy(x => (x.Rotation, x.RotationX, x.RotationY)))
        {
            Key first = rotated.First();
            int count = rotated.Count();
            string keysText = count == 1 ? "1 key is" : $"{count} keys are";
            problems.Add(new LayoutProblem(LayoutProblemSeverity.Warning,
                                           $"{keysText} rotated by {Format(first.Rotation)} degrees around {Format(first.RotationX)}u, {Format(first.RotationY)}u. LEDs cannot be rotated, they are placed unrotated.",
                                           source, first.Legend.Line, first.Legend.Position) { Kind = LayoutProblemKind.Import });
        }
    }

    #endregion

    // Like "1.5u" is read
    private static float ToMm(double units) => (float)((double)(float)units * UNIT);

    private static string Format(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    #endregion

    private sealed class Key
    {
        #region Properties & Fields

        public KleString Legend { get; }

        public double Left { get; }
        public double Top { get; }
        public double Right { get; }
        public double Bottom { get; }

        // In 0..1 of the box, null for a rectangle
        public string? ShapeData { get; }

        // In mm, the size of the box
        public float X { get; private set; }
        public float Y { get; }
        public float Width { get; }
        public float Height { get; }

        public double Rotation { get; }
        public double RotationX { get; }
        public double RotationY { get; }

        public ImmutableArray<string> Candidates { get; set; } = [];
        public string? Id { get; set; }
        public string? Duplicate { get; set; }

        #endregion

        #region Constructors

        public Key(KleString legend, double x, double y, double width, double height, double x2, double y2, double width2, double height2,
                   double rotation, double rotationX, double rotationY)
        {
            Legend = legend;
            Rotation = rotation;
            RotationX = rotationX;
            RotationY = rotationY;

            Left = Math.Min(x, x2);
            Top = Math.Min(y, y2);
            Right = Math.Max(x + width, x2 + width2);
            Bottom = Math.Max(y + height, y2 + height2);
            ShapeData = CreateShape([(x, y, x + width, y + height), (x2, y2, x2 + width2, y2 + height2)]);

            Y = ToMm(Top);
            Width = ToMm(Right - Left);
            Height = ToMm(Bottom - Top);
        }

        #endregion

        #region Methods

        // Rectangles of the same height next to each other on the same line, like the writer makes rows
        public bool Continues(Key previous)
            => (ShapeData == null) && (previous.ShapeData == null) && (Rotation == previous.Rotation)
            && (Math.Abs(Top - previous.Top) < TOLERANCE) && (Math.Abs(Bottom - previous.Bottom) < TOLERANCE) && (Left >= (previous.Right - TOLERANCE));

        // The position of the key in its run, a shape is placed on its own
        public void Place(float position) => X = ShapeData == null ? position : ToMm(Left);

        // The outline of the rectangles, null if they fill their box or are not one piece
        private string? CreateShape((double Left, double Top, double Right, double Bottom)[] rectangles)
        {
            double[] xs = [.. rectangles.SelectMany(r => new[] { r.Left, r.Right }).Distinct().Order()];
            double[] ys = [.. rectangles.SelectMany(r => new[] { r.Top, r.Bottom }).Distinct().Order()];

            bool IsFilled(int i, int j)
            {
                if ((i < 0) || (j < 0) || (i >= (xs.Length - 1)) || (j >= (ys.Length - 1))) return false;

                double cx = (xs[i] + xs[i + 1]) / 2;
                double cy = (ys[j] + ys[j + 1]) / 2;
                return rectangles.Any(r => (cx > r.Left) && (cx < r.Right) && (cy > r.Top) && (cy < r.Bottom));
            }

            // The edges of filled cells to empty ones, clockwise
            Dictionary<(int, int), (int, int)> edges = [];
            bool isRectangle = true;
            for (int i = 0; i < (xs.Length - 1); i++)
                for (int j = 0; j < (ys.Length - 1); j++)
                {
                    if (!IsFilled(i, j))
                    {
                        isRectangle = false;
                        continue;
                    }

                    if (!IsFilled(i, j - 1) && !edges.TryAdd((i, j), (i + 1, j))) return null;
                    if (!IsFilled(i + 1, j) && !edges.TryAdd((i + 1, j), (i + 1, j + 1))) return null;
                    if (!IsFilled(i, j + 1) && !edges.TryAdd((i + 1, j + 1), (i, j + 1))) return null;
                    if (!IsFilled(i - 1, j) && !edges.TryAdd((i, j + 1), (i, j))) return null;
                }

            if (isRectangle) return null;

            // One loop through every edge, otherwise it is more than one piece
            List<(int X, int Y)> points = [];
            (int, int) start = edges.Keys.Min();
            (int, int) point = start;
            do
            {
                points.Add(point);
                point = edges[point];
            } while ((point != start) && (points.Count <= edges.Count));

            if ((point != start) || (points.Count != edges.Count)) return null;

            // Only the corners
            List<(int X, int Y)> corners = [];
            for (int i = 0; i < points.Count; i++)
            {
                (int X, int Y) previous = points[(i + points.Count - 1) % points.Count];
                (int X, int Y) next = points[(i + 1) % points.Count];
                if (((previous.X == points[i].X) && (next.X == points[i].X)) || ((previous.Y == points[i].Y) && (next.Y == points[i].Y))) continue;

                corners.Add(points[i]);
            }

            StringBuilder path = new();
            for (int i = 0; i < corners.Count; i++)
            {
                double u = (xs[corners[i].X] - Left) / (Right - Left);
                double v = (ys[corners[i].Y] - Top) / (Bottom - Top);
                path.Append(i == 0 ? "M" : " L").Append(FormatRatio(u)).Append(',').Append(FormatRatio(v));
            }

            return path.Append(" Z").ToString();
        }

        private static string FormatRatio(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);

        #endregion
    }
}
