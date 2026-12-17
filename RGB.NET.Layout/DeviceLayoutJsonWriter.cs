using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Xml.Linq;
using RGB.NET.Core;
using Length = RGB.NET.Layout.DeviceLayoutJsonReader.Length;

namespace RGB.NET.Layout;

/// <summary>
/// Writes a <see cref="DeviceLayout"/> as JSON.
/// </summary>
/// <remarks>
/// LEDs that follow each other on a line are written as rows and columns, lengths in units if that is exact.
/// Every value is checked to be read back exactly, everything that would not be is written in mm or as a single LED.
/// </remarks>
internal sealed class DeviceLayoutJsonWriter
{
    #region Constants

    /// <summary>
    /// The URL of the schema written as '$schema'.
    /// </summary>
    internal const string SCHEMA_URL = "https://raw.githubusercontent.com/DarthAffe/RGB.NET/master/RGB.NET.Layout/DeviceLayout.v2.schema.json";

    // "1.25u", more decimals are written in mm
    private const string UNITS_FORMAT = "0.##";

    // The text of the XML content that is next to attributes or elements
    private const string XML_TEXT = "#text";

    private static readonly RGBDeviceType[] DEVICE_TYPES = Enum.GetValues<RGBDeviceType>().Where(x => BitOperations.PopCount((uint)x) == 1).ToArray();

    #endregion

    #region Properties & Fields

    private readonly Size _unit;

    #endregion

    #region Constructors

    private DeviceLayoutJsonWriter(Size unit)
    {
        this._unit = unit;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Writes the specified layout.
    /// </summary>
    /// <param name="layout">The layout to write.</param>
    /// <returns>The JSON text.</returns>
    /// <exception cref="ArgumentException">The layout contains a value the format cannot hold.</exception>
    /// <exception cref="NotSupportedException">The custom data of the layout or of a LED is not a <see cref="JsonElement"/> or an <see cref="XElement"/>.</exception>
    internal static string Write(DeviceLayout layout)
    {
        Validate(layout);
        return new DeviceLayoutJsonWriter(layout.Unit).CreateDevice(layout).Format();
    }

    #region Device

    private JsonTextObject CreateDevice(DeviceLayout layout)
    {
        JsonTextObject device = new() { IsExpanded = true };
        device.Add("$schema", JsonText.String(SCHEMA_URL));
        device.Add("format", JsonText.Raw(DeviceLayoutJsonReader.FORMAT.ToString(CultureInfo.InvariantCulture)));
        AddString(device, "name", layout.Name);
        AddString(device, "description", layout.Description);
        AddString(device, "author", layout.Author);
        AddString(device, "vendor", layout.Vendor);
        AddString(device, "model", layout.Model);

        if (!layout.Models.IsEmpty)
            device.Add("models", CreateStrings(layout.Models));

        if (!layout.UsbIds.IsEmpty)
            device.Add("usbIds", CreateStrings(layout.UsbIds.Select(x => x.ToString())));

        RGBDeviceType[] types = DEVICE_TYPES.Where(x => layout.Type.HasFlag(x)).ToArray();
        if (types.Length > 0)
            device.Add("type", types.Length == 1 ? JsonText.String(types[0].ToString()) : CreateStrings(types.Select(x => x.ToString())));

        // The size of the device is written in mm, in units it is hard to read
        if (layout.Width != 0) device.Add("w", JsonText.Number(layout.Width));
        if (layout.Height != 0) device.Add("h", JsonText.Number(layout.Height));

        if (_unit.Width.Equals(_unit.Height))
        {
            if (!_unit.Width.Equals(DeviceLayout.DEFAULT_UNIT_SIZE))
                device.Add("unit", JsonText.Number(_unit.Width));
        }
        else
        {
            JsonTextArray unit = new();
            unit.Add(JsonText.Number(_unit.Width));
            unit.Add(JsonText.Number(_unit.Height));
            device.Add("unit", unit);
        }

        AddShape(device, GetShape(layout.Shape, layout.ShapeData));
        AddImages(device, layout.Image, layout.Images);
        AddData(device, layout.CustomData);

        if (!layout.Leds.IsEmpty)
            device.Add("leds", CreateEntries(layout.Leds));

        JsonTextObject variants = new() { IsExpanded = true };
        foreach ((KeyboardLayoutType type, LayoutVariant variant) in layout.Variants.OrderBy(x => x.Key))
            if (CreateVariant(layout, variant) is { } variantObject)
                variants.Add(type.ToString(), variantObject);

        if (variants.Count > 0)
            device.Add("variants", variants);

        return device;
    }

    // Removed LEDs that are not in the layout or that the variant defines again change nothing, so they are left out, and so are images that are the ones of the layout
    private JsonTextObject? CreateVariant(DeviceLayout layout, LayoutVariant variant)
    {
        HashSet<string> baseIds = new(layout.Leds.Select(x => x.Id), StringComparer.OrdinalIgnoreCase);
        HashSet<string> definedIds = new(variant.Leds.Select(x => x.Id), StringComparer.OrdinalIgnoreCase);
        List<string> removed = variant.RemovedLeds.Where(x => baseIds.Contains(x) && !definedIds.Contains(x))
                                      .Distinct(StringComparer.OrdinalIgnoreCase)
                                      .ToList();
        bool hasImages = variant.HasImages && (!string.Equals(variant.Image, layout.Image, StringComparison.Ordinal) || !SameImages(variant.Images, layout.Images));

        if (variant.Leds.IsEmpty && (removed.Count == 0) && !hasImages) return null;

        JsonTextObject variantObject = new() { IsExpanded = true };
        if (hasImages) AddImages(variantObject, variant.Image, variant.Images);
        if (!variant.Leds.IsEmpty) variantObject.Add("leds", CreateEntries(variant.Leds));
        if (removed.Count > 0) variantObject.Add("remove", CreateStrings(removed));

        return variantObject;
    }

    #endregion

    #region LEDs

    private JsonTextArray CreateEntries(ImmutableArray<LedLayout> leds)
    {
        JsonTextArray entries = new() { IsExpanded = true };

        int start = 0;
        while (start < leds.Length)
        {
            Run row = FindRun(leds, start, true);
            Run column = FindRun(leds, start, false);

            Run run = row.Length >= column.Length ? row : column;
            if (run.Length >= 2)
            {
                entries.Add(CreateGroup(leds, start, run));
                start += run.Length;
            }
            else
            {
                entries.Add(CreateSingle(leds[start]));
                start++;
            }
        }

        return entries;
    }

    private JsonTextObject CreateSingle(LedLayout led)
    {
        JsonTextObject entry = new();
        entry.Add("id", JsonText.String(led.Id));
        entry.Add("x", CreateLength(led.X, _unit.Width));
        entry.Add("y", CreateLength(led.Y, _unit.Height));
        if (!led.Width.Equals(_unit.Width)) entry.Add("w", CreateLength(led.Width, _unit.Width));
        if (!led.Height.Equals(_unit.Height)) entry.Add("h", CreateLength(led.Height, _unit.Height));
        AddShape(entry, GetShape(led.Shape, led.ShapeData));
        AddImages(entry, led.Image, led.Images);
        AddData(entry, led.CustomData);

        return entry;
    }

    // The LEDs of a row have the same y and height and each one starts at or after the end of the one before it, a column likewise
    private Run FindRun(ImmutableArray<LedLayout> leds, int start, bool isRow)
    {
        LedLayout first = leds[start];
        float flowUnit = isRow ? _unit.Width : _unit.Height;
        List<string> gaps = [];

        // Summed up like the reader does
        float position = isRow ? first.X + first.Width : first.Y + first.Height;
        for (int i = start + 1; i < leds.Length; i++)
        {
            LedLayout led = leds[i];
            bool isInLine = isRow
                                ? led.Y.Equals(first.Y) && led.Height.Equals(first.Height)
                                : led.X.Equals(first.X) && led.Width.Equals(first.Width);
            if (!isInLine) break;

            float target = isRow ? led.X : led.Y;
            string? gap = FindGap(position, target, flowUnit);
            if (gap == null) break;

            gaps.Add(gap);
            position = isRow ? led.X + led.Width : led.Y + led.Height;
        }

        return new Run(isRow, gaps);
    }

    private JsonTextObject CreateGroup(ImmutableArray<LedLayout> leds, int start, Run run)
    {
        bool isRow = run.IsRow;
        LedLayout first = leds[start];
        List<LedLayout> items = leds.Skip(start).Take(run.Length).ToList();

        // The most common values are the defaults of the group
        float flowSize = MostCommon(items.Select(x => isRow ? x.Width : x.Height));
        (Shape Shape, string? Data) shape = MostCommon(items.Select(x => GetShape(x.Shape, x.ShapeData)));
        string gap = MostCommon(run.Gaps);

        JsonTextObject header = new();
        header.Add("x", CreateLength(first.X, _unit.Width));
        header.Add("y", CreateLength(first.Y, _unit.Height));

        JsonTextObject group = new();
        group.Add(isRow ? "row" : "column", header);

        float width = isRow ? flowSize : first.Width;
        float height = isRow ? first.Height : flowSize;
        if (!width.Equals(_unit.Width)) group.Add("w", CreateLength(width, _unit.Width));
        if (!height.Equals(_unit.Height)) group.Add("h", CreateLength(height, _unit.Height));
        if (gap != "0") group.Add("gap", JsonText.Raw(gap));
        AddShape(group, shape);

        JsonTextArray ledArray = new();
        for (int i = 0; i < items.Count; i++)
        {
            LedLayout led = items[i];

            JsonTextObject item = new();
            item.Add("id", JsonText.String(led.Id));

            // The first LED starts at the position of the group
            if ((i > 0) && (run.Gaps[i - 1] != gap)) item.Add("gap", JsonText.Raw(run.Gaps[i - 1]));

            float ledFlowSize = isRow ? led.Width : led.Height;
            if (!ledFlowSize.Equals(flowSize)) item.Add(isRow ? "w" : "h", CreateLength(ledFlowSize, isRow ? _unit.Width : _unit.Height));

            (Shape, string?) ledShape = GetShape(led.Shape, led.ShapeData);
            if (ledShape != shape) AddShape(item, ledShape, true);

            AddImages(item, led.Image, led.Images);
            AddData(item, led.CustomData);

            ledArray.Add(item.Count == 1 ? JsonText.String(led.Id) : item);
        }

        group.Add("leds", ledArray);
        return group;
    }

    #endregion

    #region Values

    // A length in units if that is exact and not longer than in mm
    private static JsonTextValue CreateLength(float value, float unit)
    {
        string mm = value.ToString(CultureInfo.InvariantCulture);
        string? units = GetUnits(value, unit);

        return (units != null) && (new Length(float.Parse(units, CultureInfo.InvariantCulture), true).Resolve(unit) == value) && ((units.Length + 1) <= mm.Length)
                   ? JsonText.String($"{units}u")
                   : JsonText.Raw(mm);
    }

    /// <summary>
    /// Finds the gap that moves the reader from <paramref name="position"/> exactly to <paramref name="target"/>.
    /// </summary>
    /// <returns>The JSON text of the gap or <c>null</c> if it would be negative or there is none.</returns>
    private static string? FindGap(float position, float target, float unit)
    {
        float difference = target - position;
        if (!(difference >= 0)) return null;
        if (difference == 0) return "0";

        // The difference can be rounded, one of the floats next to it can fit instead
        float? mm = null;
        float gap = difference;
        for (int i = 0; (i < 4) && (mm == null); i++)
        {
            float result = position + gap;
            if (result == target)
                mm = gap;
            else
                gap = result < target ? float.BitIncrement(gap) : float.BitDecrement(gap);
        }

        string? mmText = mm?.ToString(CultureInfo.InvariantCulture);
        string? units = GetUnits(difference, unit);
        if ((units != null) && ((position + new Length(float.Parse(units, CultureInfo.InvariantCulture), true).Resolve(unit)) == target)
         && ((mmText == null) || ((units.Length + 1) <= mmText.Length)))
            return $"\"{units}u\"";

        return mmText;
    }

    // The value in units with up to two decimals, the caller checks if it is exact
    private static string? GetUnits(float value, float unit)
    {
        double units = Math.Round(value / (double)unit, 2);
        return units == 0 ? null : units.ToString(UNITS_FORMAT, CultureInfo.InvariantCulture);
    }

    // A custom shape without a path cannot be written, it is drawn as a rectangle anyway
    private static (Shape Shape, string? Data) GetShape(Shape shape, string? data)
        => shape switch
        {
            Shape.Custom when data != null => (Shape.Custom, data),
            Shape.Circle => (Shape.Circle, null),
            _ => (Shape.Rectangle, null)
        };

    private static void AddShape(JsonTextObject target, (Shape Shape, string? Data) shape, bool writeDefault = false)
    {
        if ((shape.Shape == Shape.Rectangle) && !writeDefault) return;

        target.Add("shape", JsonText.String(shape.Data ?? shape.Shape.ToString()));
    }

    private static bool SameImages(ImmutableDictionary<string, string> a, ImmutableDictionary<string, string> b)
        => (a.Count == b.Count) && a.All(x => b.TryGetValue(x.Key, out string? path) && string.Equals(x.Value, path, StringComparison.Ordinal));

    private static void AddImages(JsonTextObject target, string? image, ImmutableDictionary<string, string> images)
    {
        if (image != null) target.Add("image", JsonText.String(image));
        if (images.IsEmpty) return;

        JsonTextObject imagesObject = new();
        foreach ((string name, string path) in images.OrderBy(x => x.Key, StringComparer.Ordinal))
            imagesObject.Add(name, JsonText.String(path));

        target.Add("images", imagesObject);
    }

    private static void AddData(JsonTextObject target, object? data)
    {
        if (data == null) return;

        target.Add("data", data switch
        {
            JsonElement element => JsonText.From(element),
            XElement element => FromXml(element),
            _ => throw new NotSupportedException($"Custom data of the type '{data.GetType().Name}' cannot be saved. Use a JsonElement or an XElement.")
        });
    }

    // Attributes and child elements become properties, repeated elements an array and an element with only text a string
    private static JsonText FromXml(XElement element)
    {
        List<XAttribute> attributes = element.Attributes().Where(x => !x.IsNamespaceDeclaration).ToList();
        if ((attributes.Count == 0) && !element.HasElements) return JsonText.String(element.Value);

        JsonTextObject obj = new();
        foreach (XAttribute attribute in attributes)
            obj.Add(attribute.Name.LocalName, JsonText.String(attribute.Value));

        foreach (IGrouping<string, XElement> children in element.Elements().GroupBy(x => x.Name.LocalName))
        {
            if (children.Count() == 1)
                obj.Add(children.Key, FromXml(children.First()));
            else
            {
                JsonTextArray array = new();
                foreach (XElement child in children)
                    array.Add(FromXml(child));
                obj.Add(children.Key, array);
            }
        }

        string text = string.Concat(element.Nodes().OfType<XText>().Select(x => x.Value)).Trim();
        if (text.Length > 0) obj.Add(XML_TEXT, JsonText.String(text));

        return obj;
    }

    private static void AddString(JsonTextObject target, string name, string? value)
    {
        if (value != null)
            target.Add(name, JsonText.String(value));
    }

    private static JsonTextArray CreateStrings(IEnumerable<string> values)
    {
        JsonTextArray array = new();
        foreach (string value in values)
            array.Add(JsonText.String(value));

        return array;
    }

    // The first of the most common values wins a tie
    private static T MostCommon<T>(IEnumerable<T> values)
        => values.GroupBy(x => x).OrderByDescending(x => x.Count()).First().Key;

    #endregion

    #region Validation

    private static void Validate(DeviceLayout layout)
    {
        CheckPositive(layout.Unit.Width, "The width of the unit");
        CheckPositive(layout.Unit.Height, "The height of the unit");
        CheckSize(layout.Width, "The width of the layout");
        CheckSize(layout.Height, "The height of the layout");
        CheckShape(layout.Shape, layout.ShapeData, "the layout");
        CheckImages(layout.Image, layout.Images, "the layout");

        foreach (string model in layout.Models)
            Check(!string.IsNullOrWhiteSpace(model), "The model names cannot be empty.");

        Check(layout.UsbIds.Distinct().Count() == layout.UsbIds.Length, "The USB ids cannot be listed more than once.");

        CheckLeds(layout.Leds, "the layout");

        foreach ((KeyboardLayoutType type, LayoutVariant variant) in layout.Variants)
        {
            Check(Enum.IsDefined(type) && (type != KeyboardLayoutType.Unknown), $"There cannot be a variant for '{type}' keyboards.");
            CheckImages(variant.Image, variant.Images, $"the variant '{type}'");
            CheckLeds(variant.Leds, $"the variant '{type}'");

            foreach (string id in variant.RemovedLeds)
                CheckId(id);
        }
    }

    private static void CheckLeds(ImmutableArray<LedLayout> leds, string context)
    {
        HashSet<string> ids = new(StringComparer.OrdinalIgnoreCase);
        foreach (LedLayout led in leds)
        {
            CheckId(led.Id);
            Check(ids.Add(led.Id), $"The LED '{led.Id}' is in {context} more than once.");

            string name = $"The LED '{led.Id}'";
            Check(float.IsFinite(led.X) && float.IsFinite(led.Y), $"{name} has a position that is not a finite number.");
            CheckSize(led.Width, $"The width of the LED '{led.Id}'");
            CheckSize(led.Height, $"The height of the LED '{led.Id}'");
            CheckShape(led.Shape, led.ShapeData, $"the LED '{led.Id}'");
            CheckImages(led.Image, led.Images, $"the LED '{led.Id}'");
        }
    }

    // The reader trims ids, surrounding whitespace would be lost
    private static void CheckId(string? id)
        => Check(!string.IsNullOrWhiteSpace(id) && (id.Trim() == id), $"'{id}' is not a valid LED id. Ids cannot be empty or start or end with whitespace.");

    private static void CheckSize(float value, string name) => Check(float.IsFinite(value) && (value >= 0), $"{name} has to be a finite number and cannot be negative.");

    private static void CheckPositive(float value, string name) => Check(float.IsFinite(value) && (value > 0), $"{name} has to be a finite number bigger than 0.");

    private static void CheckShape(Shape shape, string? data, string context)
    {
        if ((shape == Shape.Custom) && (data != null))
            Check(data.TrimStart().StartsWith('M') || data.TrimStart().StartsWith('m'), $"The shape of {context} has to be an SVG path starting with 'M'.");
    }

    private static void CheckImages(string? image, ImmutableDictionary<string, string> images, string context)
    {
        Check((image == null) || !string.IsNullOrWhiteSpace(image), $"The image of {context} cannot be empty.");
        foreach ((string name, string path) in images)
            Check(!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(path), $"The names and paths of the images of {context} cannot be empty.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new ArgumentException(message);
    }

    #endregion

    #endregion

    /// <summary>
    /// Represents LEDs that can be written as a row or a column.
    /// </summary>
    /// <param name="IsRow"><c>true</c> for a row; <c>false</c> for a column.</param>
    /// <param name="Gaps">The JSON text of the gap before each LED after the first one.</param>
    private sealed record Run(bool IsRow, List<string> Gaps)
    {
        public int Length => Gaps.Count + 1;
    }
}
