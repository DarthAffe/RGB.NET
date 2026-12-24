using System;
using System.Buffers;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Unicode;
using RGB.NET.Core;

namespace RGB.NET.Layout;

/// <summary>
/// Reads a <see cref="DeviceLayout"/> from JSON.
/// </summary>
/// <remarks>
/// Comments and trailing commas are allowed. Unknown properties are errors, only the content of 'data' is free.
/// Errors contain the line and position they are found at.
/// </remarks>
internal sealed class DeviceLayoutJsonReader
{
    #region Constants

    /// <summary>
    /// The version of the format this reader reads.
    /// </summary>
    internal const int FORMAT = 2;

    private const string SCHEMA = "$schema";
    private const string FORMAT_NAME = "format";
    private const string NAME = "name";
    private const string DESCRIPTION = "description";
    private const string AUTHOR = "author";
    private const string VENDOR = "vendor";
    private const string MODEL = "model";
    private const string MODELS = "models";
    private const string USB_IDS = "usbIds";
    private const string TYPE = "type";
    private const string UNIT = "unit";
    private const string SHAPE = "shape";
    private const string IMAGE = "image";
    private const string IMAGES = "images";
    private const string DATA = "data";
    private const string LEDS = "leds";
    private const string VARIANTS = "variants";
    private const string REMOVE = "remove";
    private const string ID = "id";
    private const string ROW = "row";
    private const string COLUMN = "column";
    private const string GRID = "grid";
    private const string RING = "ring";
    private const string FIRST = "first";
    private const string COUNT = "count";
    private const string X = "x";
    private const string Y = "y";
    private const string W = "w";
    private const string H = "h";
    private const string GAP = "gap";
    private const string COLUMNS = "columns";
    private const string ROWS = "rows";
    private const string PITCH = "pitch";
    private const string ORDER = "order";
    private const string RADIUS = "radius";
    private const string START = "start";
    private const string SPAN = "span";
    private const string DIRECTION = "direction";

    private const string ORDER_ROWS = "Rows";
    private const string ORDER_COLUMNS = "Columns";
    private const string ORDER_SNAKE_ROWS = "SnakeRows";
    private const string ORDER_SNAKE_COLUMNS = "SnakeColumns";
    private const string CLOCKWISE = "Clockwise";
    private const string COUNTERCLOCKWISE = "Counterclockwise";

    private const string LENGTH_HINT = "Use a number in mm or a string in units like \"1.5u\".";

    private static ReadOnlySpan<byte> BOM => [0xEF, 0xBB, 0xBF];

    private static readonly JsonReaderOptions OPTIONS = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    private static readonly string[] DEVICE_PROPERTIES = [SCHEMA, FORMAT_NAME, NAME, DESCRIPTION, AUTHOR, VENDOR, MODEL, MODELS, USB_IDS, TYPE, W, H, UNIT, SHAPE, IMAGE, IMAGES, DATA, LEDS, VARIANTS];
    private static readonly string[] ENTRY_PROPERTIES = [ID, ROW, COLUMN, GRID, RING, X, Y, W, H, SHAPE, IMAGE, IMAGES, DATA, LEDS, FIRST, COUNT, GAP];
    private static readonly string[] ITEM_PROPERTIES = [ID, GAP, W, H, SHAPE, IMAGE, IMAGES, DATA];
    private static readonly string[] VARIANT_PROPERTIES = [LEDS, REMOVE, IMAGE, IMAGES];

    // The kinds of entries, every entry has exactly one of them
    private static readonly string[] KINDS = [ID, ROW, COLUMN, GRID, RING];

    // Only in a single LED, a group has them on its items or in its header
    private static readonly string[] SINGLE_PROPERTIES = [X, Y, IMAGE, IMAGES, DATA];
    // Only in a group
    private static readonly string[] GROUP_PROPERTIES = [LEDS, FIRST, COUNT, GAP];

    // The properties of the header of each group kind, the required ones first
    private static readonly Dictionary<string, (string[] All, int Required)> HEADER_PROPERTIES = new()
    {
        [ROW] = ([X, Y], 2),
        [COLUMN] = ([X, Y], 2),
        [GRID] = ([X, Y, COLUMNS, ROWS, PITCH, ORDER], 4),
        [RING] = ([X, Y, RADIUS, START, SPAN, DIRECTION], 3)
    };

    private static readonly string[] ORDERS = [ORDER_ROWS, ORDER_COLUMNS, ORDER_SNAKE_ROWS, ORDER_SNAKE_COLUMNS];
    private static readonly string[] DIRECTIONS = [CLOCKWISE, COUNTERCLOCKWISE];

    // Names that are often written instead, for example by users of the XML format
    private static readonly Dictionary<string, string> ALIASES = new(StringComparer.OrdinalIgnoreCase) { ["width"] = W, ["height"] = H };

    private static readonly string[] SHAPES = [nameof(Shape.Rectangle), nameof(Shape.Circle)];

    private static readonly string[] DEVICE_TYPES = Enum.GetValues<RGBDeviceType>()
                                                        .Where(x => BitOperations.PopCount((uint)x) == 1)
                                                        .Select(x => x.ToString())
                                                        .ToArray();

    private static readonly string[] KEYBOARD_LAYOUTS = Enum.GetValues<KeyboardLayoutType>()
                                                            .Where(x => x != KeyboardLayoutType.Unknown)
                                                            .Select(x => x.ToString())
                                                            .ToArray();

    #endregion

    #region Properties & Fields

    private readonly ReadOnlyMemory<byte> _json;
    private readonly string? _source;
    private readonly LayoutLocations? _locations;
    private int[]? _lineStarts;

    #endregion

    #region Constructors

    private DeviceLayoutJsonReader(ReadOnlyMemory<byte> json, string? source, LayoutLocations? locations)
    {
        this._json = json.Span.StartsWith(BOM) ? json[BOM.Length..] : json;
        this._source = source;
        this._locations = locations;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Reads a layout from the specified JSON.
    /// </summary>
    /// <param name="json">The UTF-8 encoded JSON.</param>
    /// <param name="source">The file or source name used in errors and as <see cref="DeviceLayout.Source"/>.</param>
    /// <param name="locations">Collects where the properties and LEDs are written, if not <c>null</c>.</param>
    /// <returns>The layout.</returns>
    /// <exception cref="LayoutException">The JSON is not a valid layout.</exception>
    internal static DeviceLayout Read(ReadOnlyMemory<byte> json, string? source, LayoutLocations? locations = null)
        => new DeviceLayoutJsonReader(json, source, locations).Read();

    private DeviceLayout Read()
    {
        if (_json.Span.IndexOfAnyExcept(" \t\r\n"u8) < 0) throw CreateError("The layout is empty.", 0);

        // The reader only checks the text it decodes, so a file in another encoding would fail somewhere later
        int invalidOffset = FindInvalidUtf8(_json.Span);
        if (invalidOffset >= 0) throw CreateError("The layout is not saved as UTF-8.", invalidOffset);

        DeviceData device;
        try
        {
            // The format is checked first, a newer layout fails with that instead of an unknown property
            CheckFormat();
            device = ReadDevice();
        }
        catch (JsonException ex)
        {
            throw CreateError(ex);
        }

        return Resolve(device);
    }

    #region Reading

    private void CheckFormat()
    {
        Utf8JsonReader reader = new(_json.Span, OPTIONS);
        if (!reader.Read() || (reader.TokenType != JsonTokenType.StartObject)) throw CreateError("The layout has to be a JSON object.", reader.TokenStartIndex);

        while (Next(ref reader) == JsonTokenType.PropertyName)
        {
            bool isFormat = reader.ValueTextEquals(FORMAT_NAME);
            Next(ref reader);

            if (!isFormat)
            {
                reader.Skip();
                continue;
            }

            if ((reader.TokenType != JsonTokenType.Number) || !reader.TryGetInt32(out int format) || (format < FORMAT))
                throw CreateError($"'{FORMAT_NAME}' has to be {FORMAT}.", reader.TokenStartIndex);

            if (format > FORMAT)
                throw CreateError($"The layout has the format {format}, but this version of RGB.NET only reads format {FORMAT}. Update RGB.NET to load it.", reader.TokenStartIndex);

            return;
        }

        throw CreateError($"The layout has no '{FORMAT_NAME}'. Add \"{FORMAT_NAME}\": {FORMAT}.", 0);
    }

    private DeviceData ReadDevice()
    {
        Utf8JsonReader reader = new(_json.Span, OPTIONS);
        reader.Read();

        DeviceData device = new();
        HashSet<string> names = [];
        while (Next(ref reader) == JsonTokenType.PropertyName)
        {
            (string name, long nameOffset) = ReadName(ref reader, names);
            _locations?.AddProperty(name, GetLocation(nameOffset));
            Next(ref reader);

            switch (name)
            {
                case SCHEMA: ReadString(ref reader, name); break;
                case FORMAT_NAME: reader.Skip(); break; // Checked before
                case NAME: device.Name = ReadString(ref reader, name); break;
                case DESCRIPTION: device.Description = ReadString(ref reader, name); break;
                case AUTHOR: device.Author = ReadString(ref reader, name); break;
                case VENDOR: device.Vendor = ReadString(ref reader, name); break;
                case MODEL: device.Model = ReadString(ref reader, name); break;
                case MODELS: device.Models = ReadModels(ref reader); break;
                case USB_IDS: device.UsbIds = ReadUsbIds(ref reader); break;
                case TYPE: device.Type = ReadDeviceType(ref reader); break;
                case W:
                    device.Width = ReadLength(ref reader, name, false);
                    device.WidthOffset = reader.TokenStartIndex;
                    break;
                case H:
                    device.Height = ReadLength(ref reader, name, false);
                    device.HeightOffset = reader.TokenStartIndex;
                    break;
                case UNIT: device.Unit = ReadUnit(ref reader); break;
                case SHAPE: device.Shape = ReadShape(ref reader); break;
                case IMAGE: device.Image = ReadText(ref reader, name); break;
                case IMAGES: device.Images = ReadImages(ref reader); break;
                case DATA: device.Data = ReadData(ref reader); break;
                case LEDS: device.Leds = ReadEntries(ref reader); break;
                case VARIANTS: device.Variants = ReadVariants(ref reader); break;
                default: throw UnknownProperty(name, nameOffset, "the layout", DEVICE_PROPERTIES);
            }
        }

        // The reader throws if anything but comments follows
        reader.Read();

        return device;
    }

    private List<EntryData> ReadEntries(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.StartArray) throw CreateError($"'{LEDS}' has to be an array.", reader.TokenStartIndex);

        List<EntryData> entries = [];
        while (Next(ref reader) != JsonTokenType.EndArray)
            entries.Add(ReadEntry(ref reader));

        return entries;
    }

    private EntryData ReadEntry(ref Utf8JsonReader reader)
    {
        EntryData entry = new(reader.TokenStartIndex);
        if (reader.TokenType != JsonTokenType.StartObject) throw CreateError("A LED entry has to be an object.", entry.Offset);

        HashSet<string> names = [];
        while (Next(ref reader) == JsonTokenType.PropertyName)
        {
            (string name, long nameOffset) = ReadName(ref reader, names);
            Next(ref reader);
            entry.Names.Add((name, nameOffset));

            switch (name)
            {
                case ROW or COLUMN or GRID or RING: entry.Group = ReadGroup(ref reader, name); break;
                case X: entry.X = ReadLength(ref reader, name, true); break;
                case Y: entry.Y = ReadLength(ref reader, name, true); break;
                case LEDS:
                    entry.ItemsOffset = reader.TokenStartIndex;
                    entry.Items = ReadItems(ref reader);
                    break;
                case FIRST:
                    entry.First = ReadText(ref reader, name).Trim();
                    entry.FirstOffset = reader.TokenStartIndex;
                    break;
                case COUNT:
                    entry.Count = ReadCount(ref reader, name);
                    entry.CountOffset = reader.TokenStartIndex;
                    break;
                default:
                    if (!ReadLedProperty(ref reader, name, entry.Led))
                        throw UnknownProperty(name, nameOffset, "a LED entry", ENTRY_PROPERTIES);
                    break;
            }
        }

        CheckEntry(entry);
        return entry;
    }

    private void CheckEntry(EntryData entry)
    {
        List<(string Name, long Offset)> kinds = entry.Names.Where(x => KINDS.Contains(x.Name)).ToList();
        if (kinds.Count == 0) throw CreateError($"A LED entry needs '{ID}' for a single LED or '{ROW}', '{COLUMN}', '{GRID}' or '{RING}' for a group of LEDs.", entry.Offset);
        if (kinds.Count > 1) throw CreateError($"A LED entry can only have one of {JoinNames(KINDS, "and")}.", kinds[1].Offset);

        string kind = kinds[0].Name;
        entry.Kind = kind;

        if (kind == ID)
        {
            foreach ((string name, long offset) in entry.Names)
                if (GROUP_PROPERTIES.Contains(name))
                    throw CreateError(name == GAP ? GapNotAllowed(ID) : $"'{name}' is only allowed in a group, an entry with '{ROW}', '{COLUMN}', '{GRID}' or '{RING}'.", offset);

            if (entry.X == null) throw CreateError($"The LED '{entry.Led.Id}' has no '{X}'.", entry.Offset);
            if (entry.Y == null) throw CreateError($"The LED '{entry.Led.Id}' has no '{Y}'.", entry.Offset);
            return;
        }

        bool hasGaps = kind is ROW or COLUMN;
        foreach ((string name, long offset) in entry.Names)
        {
            if (name is X or Y)
                throw CreateError($"'{name}' is not allowed in a {kind}. The position goes into '{kind}': {{ \"{X}\": …, \"{Y}\": … }}.", offset);

            if (SINGLE_PROPERTIES.Contains(name))
                throw CreateError($"'{name}' is not allowed in a {kind}. Write the LED in '{LEDS}' as an object with '{ID}' and '{name}'.", offset);

            if ((name == GAP) && !hasGaps) throw CreateError(GapNotAllowed(kind), offset);
        }

        if ((entry.Items != null) && (entry.First != null))
            throw CreateError($"'{LEDS}' and '{FIRST}' cannot be used together. List the LEDs in '{LEDS}' or number them with '{FIRST}' and '{COUNT}'.", entry.FirstOffset);

        if ((entry.Count != null) && (entry.First == null)) throw CreateError($"'{COUNT}' is only allowed with '{FIRST}'.", entry.CountOffset);

        long cells = kind == GRID ? (long)entry.Group!.Columns * entry.Group.Rows : long.MaxValue;
        if (entry.First != null)
        {
            // A grid without a count is full
            if ((entry.Count == null) && (kind != GRID)) throw CreateError($"The {kind} needs '{COUNT}' with '{FIRST}'.", entry.FirstOffset);
            if (entry.Count > cells) throw CreateError($"The grid has {cells} cells, but '{COUNT}' is {entry.Count}.", entry.CountOffset);

            entry.Items = NumberLeds(entry, entry.Count ?? cells);
        }
        else if (entry.Items == null)
            throw CreateError($"The {kind} has no '{LEDS}' or '{FIRST}'.", entry.Offset);
        else if (entry.Items.Count > cells)
            throw CreateError($"The grid has {cells} cells, but {entry.Items.Count} LEDs in '{LEDS}'.", entry.ItemsOffset);

        if (!hasGaps)
            foreach (LedData item in entry.Items)
                if (item.Gap != null)
                    throw CreateError(GapNotAllowed(kind), item.GapOffset);
    }

    private static string GapNotAllowed(string kind)
        => kind switch
        {
            GRID => $"'{GAP}' is only allowed in a row or a column. The distance between the LEDs of a grid is set by '{PITCH}' in '{GRID}'.",
            RING => $"'{GAP}' is only allowed in a row or a column. The LEDs of a ring are spread over '{SPAN}' in '{RING}'.",
            _ => $"'{GAP}' is only allowed in a row or a column."
        };

    // Steps through the numbers of the LedId family of 'first', like LedStripe1, LedStripe2, …
    private List<LedData> NumberLeds(EntryData entry, long count)
    {
        string first = entry.First!;
        if (!LedIdNames.TryGetName(first, out string? name))
            throw CreateError($"'{first}' is not a LED id.{NameSuggestions.GetHint(first, LedIdNames.Names)}", entry.FirstOffset);

        int numberStart = name.Length;
        while ((numberStart > 0) && char.IsAsciiDigit(name[numberStart - 1]))
            numberStart--;

        if (numberStart == name.Length)
            throw CreateError($"'{FIRST}' needs a numbered LED id like \"LedStripe1\", '{name}' has no number.", entry.FirstOffset);

        string family = name[..numberStart];
        int number = int.Parse(name.AsSpan(numberStart), CultureInfo.InvariantCulture);

        List<LedData> leds = [];
        for (long i = 0; i < count; i++)
        {
            if (!LedIdNames.TryGetName(family + (number + i).ToString(CultureInfo.InvariantCulture), out string? id))
            {
                string last = family + (number + i - 1).ToString(CultureInfo.InvariantCulture);
                throw entry.Count == null
                          ? CreateError($"The grid has {count} cells, but the LEDs from '{name}' end at '{last}'. Set '{COUNT}' if not every cell has a LED.", entry.FirstOffset)
                          : CreateError($"{count} LEDs from '{name}' go past the last LED of the family, '{last}'.", entry.CountOffset);
            }

            LedData led = new(entry.FirstOffset);
            led.SetId(id, entry.FirstOffset);
            leds.Add(led);
        }

        return leds;
    }

    private GroupData ReadGroup(ref Utf8JsonReader reader, string kind)
    {
        (string[] properties, int requiredCount) = HEADER_PROPERTIES[kind];
        string[] required = properties[..requiredCount];

        GroupData group = new(reader.TokenStartIndex);
        if (reader.TokenType != JsonTokenType.StartObject) throw CreateError($"'{kind}' has to be an object with {JoinNames(required, "and")}.", group.Offset);

        HashSet<string> names = [];
        while (Next(ref reader) == JsonTokenType.PropertyName)
        {
            (string name, long nameOffset) = ReadName(ref reader, names);
            Next(ref reader);

            if (!properties.Contains(name)) throw UnknownProperty(name, nameOffset, $"'{kind}'", properties);

            switch (name)
            {
                case X: group.X = ReadLength(ref reader, name, true); break;
                case Y: group.Y = ReadLength(ref reader, name, true); break;
                case COLUMNS: group.Columns = ReadCount(ref reader, name); break;
                case ROWS: group.Rows = ReadCount(ref reader, name); break;
                case PITCH: group.Pitch = ReadPitch(ref reader); break;
                case ORDER: group.Order = ReadKeyword(ref reader, name, ORDERS); break;
                case RADIUS: group.Radius = ReadPositiveLength(ref reader, name); break;
                case START: group.Start = ReadAngle(ref reader, name); break;
                case SPAN: group.Span = ReadSpan(ref reader); break;
                case DIRECTION: group.Direction = ReadKeyword(ref reader, name, DIRECTIONS); break;
            }
        }

        foreach (string name in required)
            if (!names.Contains(name))
                throw CreateError($"'{kind}' has no '{name}'.", group.Offset);

        return group;
    }

    private (Length X, Length Y) ReadPitch(ref Utf8JsonReader reader)
    {
        const string MESSAGE = $"'{PITCH}' has to be a length or an array [x, y] of lengths, bigger than 0.";

        if (reader.TokenType != JsonTokenType.StartArray)
        {
            Length pitch = ReadPositiveLength(ref reader, PITCH);
            return (pitch, pitch);
        }

        long offset = reader.TokenStartIndex;
        List<Length> pitches = [];
        while (Next(ref reader) != JsonTokenType.EndArray)
            pitches.Add(ReadPositiveLength(ref reader, PITCH));

        if (pitches.Count != 2) throw CreateError(MESSAGE, offset);

        return (pitches[0], pitches[1]);
    }

    private int ReadCount(ref Utf8JsonReader reader, string name)
    {
        if ((reader.TokenType != JsonTokenType.Number) || !reader.TryGetInt32(out int value) || (value < 1))
            throw CreateError($"'{name}' has to be a whole number bigger than 0.", reader.TokenStartIndex);

        return value;
    }

    private double ReadAngle(ref Utf8JsonReader reader, string name)
    {
        if ((reader.TokenType != JsonTokenType.Number) || !reader.TryGetDouble(out double value) || !double.IsFinite(value))
            throw CreateError($"'{name}' has to be a number of degrees.", reader.TokenStartIndex);

        return value;
    }

    private double ReadSpan(ref Utf8JsonReader reader)
    {
        double span = ReadAngle(ref reader, SPAN);
        if (span is <= 0 or > 360) throw CreateError($"'{SPAN}' has to be bigger than 0 and at most 360 degrees.", reader.TokenStartIndex);

        return span;
    }

    private string ReadKeyword(ref Utf8JsonReader reader, string name, string[] values)
    {
        string text = ReadString(ref reader, name);
        if (values.Contains(text)) return text;

        throw CreateError($"'{text}' is not a valid value for '{name}'. Valid values are: {string.Join(", ", values)}.{NameSuggestions.GetHint(text, values)}", reader.TokenStartIndex);
    }

    // 'x', 'y' and 'z'
    private static string JoinNames(string[] names, string conjunction)
        => names.Length == 1
               ? $"'{names[0]}'"
               : $"{string.Join(", ", names[..^1].Select(x => $"'{x}'"))} {conjunction} '{names[^1]}'";

    private List<LedData> ReadItems(ref Utf8JsonReader reader)
    {
        long offset = reader.TokenStartIndex;
        if (reader.TokenType != JsonTokenType.StartArray) throw CreateError($"'{LEDS}' has to be an array.", offset);

        List<LedData> items = [];
        while (Next(ref reader) != JsonTokenType.EndArray)
        {
            if (reader.TokenType == JsonTokenType.String)
            {
                LedData item = new(reader.TokenStartIndex);
                item.SetId(ReadText(ref reader, ID), reader.TokenStartIndex);
                items.Add(item);
            }
            else if (reader.TokenType == JsonTokenType.StartObject)
                items.Add(ReadItem(ref reader));
            else
                throw CreateError($"A LED in '{LEDS}' has to be an id or an object with '{ID}'.", reader.TokenStartIndex);
        }

        if (items.Count == 0) throw CreateError($"'{LEDS}' of a group cannot be empty.", offset);

        return items;
    }

    private LedData ReadItem(ref Utf8JsonReader reader)
    {
        LedData item = new(reader.TokenStartIndex);

        HashSet<string> names = [];
        while (Next(ref reader) == JsonTokenType.PropertyName)
        {
            (string name, long nameOffset) = ReadName(ref reader, names);
            Next(ref reader);

            if (!ReadLedProperty(ref reader, name, item))
                throw UnknownProperty(name, nameOffset, "a LED of a group", ITEM_PROPERTIES);
        }

        if (item.Id == null) throw CreateError($"A LED in '{LEDS}' has no '{ID}'.", item.Offset);

        return item;
    }

    // Reads the properties single LEDs and the LEDs of groups share
    private bool ReadLedProperty(ref Utf8JsonReader reader, string name, LedData led)
    {
        switch (name)
        {
            case ID: led.SetId(ReadText(ref reader, name), reader.TokenStartIndex); return true;
            case W: led.Width = ReadLength(ref reader, name, false); return true;
            case H: led.Height = ReadLength(ref reader, name, false); return true;
            case GAP:
                led.Gap = ReadLength(ref reader, name, true);
                led.GapOffset = reader.TokenStartIndex;
                return true;
            case SHAPE: led.Shape = ReadShape(ref reader); return true;
            case IMAGE: led.Image = ReadText(ref reader, name); return true;
            case IMAGES: led.Images = ReadImages(ref reader); return true;
            case DATA: led.Data = ReadData(ref reader); return true;
            default: return false;
        }
    }

    private Dictionary<KeyboardLayoutType, VariantData> ReadVariants(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.StartObject) throw CreateError($"'{VARIANTS}' has to be an object with the keyboard layouts as names.", reader.TokenStartIndex);

        Dictionary<KeyboardLayoutType, VariantData> variants = [];
        HashSet<string> names = [];
        while (Next(ref reader) == JsonTokenType.PropertyName)
        {
            (string name, long nameOffset) = ReadName(ref reader, names);
            Next(ref reader);

            if (name == nameof(KeyboardLayoutType.Unknown))
                throw CreateError($"There is no variant for '{name}' keyboards, they use the LEDs of the layout.", nameOffset);

            if (!TryParseEnum(name, out KeyboardLayoutType type))
                throw CreateError($"'{name}' is not a keyboard layout. Valid layouts are: {string.Join(", ", KEYBOARD_LAYOUTS)}.{NameSuggestions.GetHint(name, KEYBOARD_LAYOUTS)}", nameOffset);

            variants[type] = ReadVariant(ref reader, name, type);
        }

        return variants;
    }

    private VariantData ReadVariant(ref Utf8JsonReader reader, string name, KeyboardLayoutType type)
    {
        VariantData variant = new(name, reader.TokenStartIndex);
        if (reader.TokenType != JsonTokenType.StartObject) throw CreateError($"The variant '{name}' has to be an object.", variant.Offset);

        HashSet<string> names = [];
        while (Next(ref reader) == JsonTokenType.PropertyName)
        {
            (string propertyName, long nameOffset) = ReadName(ref reader, names);
            _locations?.AddProperty(type, propertyName, GetLocation(nameOffset));
            Next(ref reader);

            switch (propertyName)
            {
                case LEDS: variant.Leds = ReadEntries(ref reader); break;
                case REMOVE: variant.Removed = ReadRemoved(ref reader); break;
                case IMAGE: variant.Image = ReadText(ref reader, propertyName); break;
                case IMAGES: variant.Images = ReadImages(ref reader); break;
                default: throw UnknownProperty(propertyName, nameOffset, $"the variant '{name}'", VARIANT_PROPERTIES);
            }
        }

        if ((variant.Leds.Count == 0) && (variant.Removed.Count == 0) && (variant.Image == null) && variant.Images.IsEmpty)
            throw CreateError($"The variant '{name}' changes nothing. Add '{LEDS}', '{REMOVE}' or '{IMAGE}'.", variant.Offset);

        return variant;
    }

    private List<(string Id, long Offset)> ReadRemoved(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.StartArray) throw CreateError($"'{REMOVE}' has to be an array of LED ids.", reader.TokenStartIndex);

        List<(string, long)> ids = [];
        while (Next(ref reader) != JsonTokenType.EndArray)
            ids.Add((ReadText(ref reader, REMOVE).Trim(), reader.TokenStartIndex));

        return ids;
    }

    private ImmutableArray<string> ReadModels(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.StartArray) throw CreateError($"'{MODELS}' has to be an array of model names.", reader.TokenStartIndex);

        ImmutableArray<string>.Builder models = ImmutableArray.CreateBuilder<string>();
        while (Next(ref reader) != JsonTokenType.EndArray)
            models.Add(ReadText(ref reader, MODELS));

        return models.ToImmutable();
    }

    private ImmutableArray<UsbId> ReadUsbIds(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.StartArray) throw CreateError($"'{USB_IDS}' has to be an array of USB ids like \"1532:0257\".", reader.TokenStartIndex);

        ImmutableArray<UsbId>.Builder usbIds = ImmutableArray.CreateBuilder<UsbId>();
        while (Next(ref reader) != JsonTokenType.EndArray)
        {
            string text = ReadString(ref reader, USB_IDS);
            if (!UsbId.TryParse(text, out UsbId usbId))
                throw CreateError($"'{text}' in '{USB_IDS}' is not a USB id. Use the vendor and product id with 4 hexadecimal digits each, like \"1532:0257\".", reader.TokenStartIndex);
            if (usbIds.Contains(usbId))
                throw CreateError($"The USB id '{usbId}' is listed more than once.", reader.TokenStartIndex);

            usbIds.Add(usbId);
        }

        return usbIds.ToImmutable();
    }

    private RGBDeviceType ReadDeviceType(ref Utf8JsonReader reader)
    {
        if (reader.TokenType == JsonTokenType.String) return ReadDeviceTypeName(ref reader);
        if (reader.TokenType != JsonTokenType.StartArray) throw CreateError($"'{TYPE}' has to be the name of a device type or an array of names.", reader.TokenStartIndex);

        long offset = reader.TokenStartIndex;
        RGBDeviceType type = RGBDeviceType.None;
        while (Next(ref reader) != JsonTokenType.EndArray)
        {
            if (reader.TokenType != JsonTokenType.String) throw CreateError($"'{TYPE}' has to be the name of a device type or an array of names.", reader.TokenStartIndex);

            type |= ReadDeviceTypeName(ref reader);
        }

        if (type == RGBDeviceType.None) throw CreateError($"'{TYPE}' cannot be empty.", offset);

        return type;
    }

    private RGBDeviceType ReadDeviceTypeName(ref Utf8JsonReader reader)
    {
        string text = GetString(ref reader);
        if (DEVICE_TYPES.Contains(text) && TryParseEnum(text, out RGBDeviceType type)) return type;

        throw CreateError($"'{text}' is not a device type. Valid types are: {string.Join(", ", DEVICE_TYPES)}.{NameSuggestions.GetHint(text, DEVICE_TYPES)}", reader.TokenStartIndex);
    }

    private Size ReadUnit(ref Utf8JsonReader reader)
    {
        const string MESSAGE = $"'{UNIT}' has to be a number in mm or an array [width, height] in mm, bigger than 0.";

        long offset = reader.TokenStartIndex;
        if (reader.TokenType == JsonTokenType.Number)
        {
            float size = ReadPositiveNumber(ref reader, MESSAGE);
            return new Size(size, size);
        }

        if (reader.TokenType != JsonTokenType.StartArray) throw CreateError(MESSAGE, offset);

        List<float> sizes = [];
        while (Next(ref reader) != JsonTokenType.EndArray)
            sizes.Add(ReadPositiveNumber(ref reader, MESSAGE));

        if (sizes.Count != 2) throw CreateError(MESSAGE, offset);

        return new Size(sizes[0], sizes[1]);
    }

    private float ReadPositiveNumber(ref Utf8JsonReader reader, string message)
    {
        if ((reader.TokenType != JsonTokenType.Number) || !reader.TryGetSingle(out float value) || !float.IsFinite(value) || (value <= 0))
            throw CreateError(message, reader.TokenStartIndex);

        return value;
    }

    private Length ReadLength(ref Utf8JsonReader reader, string name, bool allowNegative)
    {
        long offset = reader.TokenStartIndex;

        float value;
        bool isUnits;
        if (reader.TokenType == JsonTokenType.Number)
        {
            if (!reader.TryGetSingle(out value) || !float.IsFinite(value)) throw CreateError($"'{name}' is too big.", offset);

            isUnits = false;
        }
        else if (reader.TokenType == JsonTokenType.String)
        {
            string text = GetString(ref reader);
            if (!TryParseUnits(text, out value))
                throw CreateError($"'{text}' is not a valid value for '{name}'. {LENGTH_HINT}", offset);

            isUnits = true;
        }
        else
            throw CreateError($"'{name}' has to be a length. {LENGTH_HINT}", offset);

        if (!allowNegative && (value < 0)) throw CreateError($"'{name}' cannot be negative.", offset);

        return new Length(value, isUnits);
    }

    private Length ReadPositiveLength(ref Utf8JsonReader reader, string name)
    {
        Length length = ReadLength(ref reader, name, false);
        if (length.Value == 0) throw CreateError($"'{name}' has to be bigger than 0.", reader.TokenStartIndex);

        return length;
    }

    private static bool TryParseUnits(string text, out float value)
    {
        value = 0;
        return text.EndsWith('u')
            && float.TryParse(text.AsSpan(0, text.Length - 1), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value)
            && float.IsFinite(value);
    }

    private (Shape Shape, string? Data) ReadShape(ref Utf8JsonReader reader)
    {
        string text = ReadString(ref reader, SHAPE);
        if (text == nameof(Shape.Rectangle)) return (Shape.Rectangle, null);
        if (text == nameof(Shape.Circle)) return (Shape.Circle, null);

        // Every SVG path starts with a move
        string path = text.TrimStart();
        if (path.StartsWith('M') || path.StartsWith('m')) return (Shape.Custom, text);

        throw CreateError($"'{text}' is not a shape. Use \"Rectangle\", \"Circle\" or an SVG path starting with 'M'.{NameSuggestions.GetHint(text, SHAPES)}", reader.TokenStartIndex);
    }

    private ImmutableDictionary<string, string> ReadImages(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.StartObject) throw CreateError($"'{IMAGES}' has to be an object with a path per name.", reader.TokenStartIndex);

        ImmutableDictionary<string, string>.Builder images = ImmutableDictionary.CreateBuilder<string, string>();
        HashSet<string> names = [];
        while (Next(ref reader) == JsonTokenType.PropertyName)
        {
            (string name, long nameOffset) = ReadName(ref reader, names);
            if (string.IsNullOrWhiteSpace(name)) throw CreateError($"The names in '{IMAGES}' cannot be empty.", nameOffset);

            Next(ref reader);
            images[name] = ReadText(ref reader, IMAGES);
        }

        return images.ToImmutable();
    }

    private (string name, long offset) ReadName(ref Utf8JsonReader reader, HashSet<string> names)
    {
        string name = GetString(ref reader);
        if (!names.Add(name)) throw CreateError($"The property '{name}' is defined more than once.", reader.TokenStartIndex);

        return (name, reader.TokenStartIndex);
    }

    private string ReadString(ref Utf8JsonReader reader, string name)
    {
        if (reader.TokenType != JsonTokenType.String) throw CreateError($"'{name}' has to be a string.", reader.TokenStartIndex);

        return GetString(ref reader);
    }

    // The reader does not check escapes until the text is decoded, like a lone "\uD800"
    private string GetString(ref Utf8JsonReader reader)
    {
        try
        {
            return reader.GetString()!;
        }
        catch (InvalidOperationException)
        {
            throw CreateError("The text contains an invalid \\u escape.", reader.TokenStartIndex);
        }
    }

    // The content is free, but text that cannot be decoded would only fail later, for example while saving the layout
    private JsonElement ReadData(ref Utf8JsonReader reader)
    {
        Utf8JsonReader content = reader;
        JsonElement data = JsonElement.ParseValue(ref reader);

        do
        {
            if (content.ValueIsEscaped)
                GetString(ref content);
        } while ((content.BytesConsumed < reader.BytesConsumed) && content.Read());

        return data;
    }

    private static int FindInvalidUtf8(ReadOnlySpan<byte> json)
    {
        if (Utf8.IsValid(json)) return -1;

        int offset = 0;
        while (Rune.DecodeFromUtf8(json[offset..], out _, out int consumed) == OperationStatus.Done)
            offset += consumed;

        return offset;
    }

    private string ReadText(ref Utf8JsonReader reader, string name)
    {
        string text = ReadString(ref reader, name);
        if (string.IsNullOrWhiteSpace(text)) throw CreateError($"'{name}' cannot be empty.", reader.TokenStartIndex);

        return text;
    }

    private JsonTokenType Next(ref Utf8JsonReader reader)
    {
        if (!reader.Read()) throw CreateError("The layout ends unexpectedly.", _json.Length);

        return reader.TokenType;
    }

    private LayoutException UnknownProperty(string name, long offset, string context, string[] candidates)
    {
        string? suggestion = NameSuggestions.Find(name, candidates);

        // "wdth" is closer to "width" than to "w"
        if ((suggestion == null) && (NameSuggestions.Find(name, ALIASES.Keys) is { } aliasName) && candidates.Contains(ALIASES[aliasName]))
            suggestion = ALIASES[aliasName];

        string hint = suggestion == null ? string.Empty : $" Did you mean '{suggestion}'?";
        return CreateError($"Unknown property '{name}' in {context}.{hint}", offset);
    }

    // Exact names only, numbers and other casing are not allowed
    private static bool TryParseEnum<TEnum>(string text, out TEnum value)
        where TEnum : struct, Enum
    {
        if (Array.IndexOf(Enum.GetNames<TEnum>(), text) >= 0) return Enum.TryParse(text, false, out value);

        value = default;
        return false;
    }

    #endregion

    #region Resolving

    private DeviceLayout Resolve(DeviceData device)
    {
        Size unit = device.Unit ?? new Size(DeviceLayout.DEFAULT_UNIT_SIZE, DeviceLayout.DEFAULT_UNIT_SIZE);

        List<ResolvedLed> leds = ResolveEntries(device.Leds, unit);
        AddLocations(KeyboardLayoutType.Unknown, leds);

        Dictionary<string, ResolvedLed> ids = new(StringComparer.OrdinalIgnoreCase);
        foreach (ResolvedLed led in leds)
            if (!ids.TryAdd(led.Layout.Id, led))
                throw CreateError($"The LED '{led.Layout.Id}' is defined more than once.", led.Offset);

        ImmutableDictionary<KeyboardLayoutType, LayoutVariant>.Builder variants = ImmutableDictionary.CreateBuilder<KeyboardLayoutType, LayoutVariant>();
        foreach ((KeyboardLayoutType type, VariantData variant) in device.Variants)
            variants[type] = ResolveVariant(variant, type, unit, ids);

        return new DeviceLayout
        {
            Source = _source,
            Name = device.Name,
            Description = device.Description,
            Author = device.Author,
            Vendor = device.Vendor,
            Model = device.Model,
            Models = device.Models,
            UsbIds = device.UsbIds,
            Type = device.Type,
            Shape = device.Shape.Shape,
            ShapeData = device.Shape.Data,
            Width = ResolveSize(device.Width, unit.Width, W, device.WidthOffset),
            Height = ResolveSize(device.Height, unit.Height, H, device.HeightOffset),
            Unit = unit,
            Image = device.Image,
            Images = device.Images,
            Leds = [.. leds.Select(x => x.Layout)],
            Variants = variants.ToImmutable(),
            CustomData = device.Data
        };
    }

    private float ResolveSize(Length? length, float unit, string name, long offset)
    {
        float size = length?.Resolve(unit) ?? 0;
        return float.IsFinite(size) ? size : throw CreateError($"'{name}' is too big.", offset);
    }

    private LayoutVariant ResolveVariant(VariantData variant, KeyboardLayoutType type, Size unit, Dictionary<string, ResolvedLed> baseIds)
    {
        HashSet<string> removed = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string id, long offset) in variant.Removed)
        {
            if (!baseIds.ContainsKey(id))
                throw CreateError($"The variant '{variant.Name}' removes '{id}', but the layout has no such LED.{NameSuggestions.GetHint(id, baseIds.Keys)}", offset);

            if (!removed.Add(id)) throw CreateError($"The variant '{variant.Name}' removes '{id}' more than once.", offset);
        }

        List<ResolvedLed> leds = ResolveEntries(variant.Leds, unit);
        AddLocations(type, leds);

        HashSet<string> ids = new(StringComparer.OrdinalIgnoreCase);
        foreach (ResolvedLed led in leds)
        {
            string id = led.Layout.Id;
            if (!ids.Add(id)) throw CreateError($"The LED '{id}' is defined more than once in the variant '{variant.Name}'.", led.Offset);

            if (removed.Contains(id))
                throw CreateError($"The variant '{variant.Name}' removes '{id}' and defines it again. Leave it out of '{REMOVE}' to replace it.", led.Offset);
        }

        return new LayoutVariant
        {
            Image = variant.Image,
            Images = variant.Images,
            Leds = [.. leds.Select(x => x.Layout)],
            RemovedLeds = [.. variant.Removed.Select(x => x.Id)]
        };
    }

    private void AddLocations(KeyboardLayoutType variant, List<ResolvedLed> leds)
    {
        if (_locations == null) return;

        foreach (ResolvedLed led in leds)
            _locations.AddLed(variant, led.Layout.Id, GetLocation(led.Offset));
    }

    private List<ResolvedLed> ResolveEntries(List<EntryData> entries, Size unit)
    {
        List<ResolvedLed> leds = [];
        foreach (EntryData entry in entries)
        {
            switch (entry.Kind)
            {
                case ID:
                    LedData led = entry.Led;
                    (float width, float height) = GetSize(led, null, unit);
                    leds.Add(CreateLed(led, entry.X!.Value.Resolve(unit.Width), entry.Y!.Value.Resolve(unit.Height), width, height, led.Shape));
                    break;

                case ROW or COLUMN: ResolveFlow(entry, unit, leds); break;
                case GRID: ResolveGrid(entry, unit, leds); break;
                case RING: ResolveRing(entry, unit, leds); break;
            }
        }

        return leds;
    }

    // The LEDs of a row flow to the right and are aligned at the top, the LEDs of a column flow down and are aligned at the left
    private void ResolveFlow(EntryData entry, Size unit, List<ResolvedLed> leds)
    {
        bool isRow = entry.Kind == ROW;
        LedData group = entry.Led;
        float x = entry.Group!.X.Resolve(unit.Width);
        float y = entry.Group.Y.Resolve(unit.Height);
        float flowUnit = isRow ? unit.Width : unit.Height;

        // Summed up as float like the "+" of the XML format and like code does it, so the writer finds rows with exact gaps
        float position = isRow ? x : y;
        for (int i = 0; i < entry.Items!.Count; i++)
        {
            LedData item = entry.Items[i];

            // The gap of the group is only between the LEDs, the gap of a LED is before it
            Length? gap = item.Gap ?? (i > 0 ? group.Gap : null);
            if (gap != null)
                position += gap.Value.Resolve(flowUnit);

            (float width, float height) = GetSize(item, group, unit);
            leds.Add(isRow
                         ? CreateLed(item, position, y, width, height, item.Shape ?? group.Shape)
                         : CreateLed(item, x, position, width, height, item.Shape ?? group.Shape));

            position += isRow ? width : height;
        }
    }

    // The LEDs of a grid are placed at the top left corner of their cell
    private void ResolveGrid(EntryData entry, Size unit, List<ResolvedLed> leds)
    {
        GroupData grid = entry.Group!;
        LedData group = entry.Led;
        double x = grid.X.Resolve(unit.Width);
        double y = grid.Y.Resolve(unit.Height);

        // Without a pitch the cells are as big as the LEDs of the group
        (float groupWidth, float groupHeight) = GetSize(group, null, unit);
        double pitchX = grid.Pitch?.X.Resolve(unit.Width) ?? groupWidth;
        double pitchY = grid.Pitch?.Y.Resolve(unit.Height) ?? groupHeight;

        for (int i = 0; i < entry.Items!.Count; i++)
        {
            LedData item = entry.Items[i];
            (int column, int row) = GetCell(i, grid);
            (float width, float height) = GetSize(item, group, unit);

            leds.Add(CreateLed(item, (float)(x + (column * pitchX)), (float)(y + (row * pitchY)), width, height, item.Shape ?? group.Shape));
        }
    }

    private static (int Column, int Row) GetCell(int index, GroupData grid)
    {
        int columns = grid.Columns;
        int rows = grid.Rows;

        switch (grid.Order)
        {
            case ORDER_COLUMNS: return (index / rows, index % rows);

            case ORDER_SNAKE_ROWS:
                int row = index / columns;
                int column = index % columns;
                return ((row % 2) == 0 ? column : columns - 1 - column, row);

            case ORDER_SNAKE_COLUMNS:
                column = index / rows;
                row = index % rows;
                return (column, (column % 2) == 0 ? row : rows - 1 - row);

            default: return (index % columns, index / columns);
        }
    }

    // The LEDs of a ring are centered on their point, 0° is at the top
    private void ResolveRing(EntryData entry, Size unit, List<ResolvedLed> leds)
    {
        GroupData ring = entry.Group!;
        LedData group = entry.Led;
        double centerX = ring.X.Resolve(unit.Width);
        double centerY = ring.Y.Resolve(unit.Height);
        double radius = ring.Radius!.Value.Resolve(unit.Width);
        double direction = ring.Direction == COUNTERCLOCKWISE ? -1 : 1;

        // On a full ring the last step would end on the first LED, on an arc the last LED is at the end of it
        int count = entry.Items!.Count;
        double step = ring.Span >= 360 ? ring.Span / count : (count > 1 ? ring.Span / (count - 1) : 0);

        for (int i = 0; i < count; i++)
        {
            LedData item = entry.Items[i];
            (float width, float height) = GetSize(item, group, unit);

            // SinCosPi is exact for multiples of 90°
            (double sin, double cos) = double.SinCosPi((ring.Start + (direction * i * step)) / 180);
            double x = centerX + (radius * sin);
            double y = centerY - (radius * cos);

            leds.Add(CreateLed(item, (float)(x - (width / 2.0)), (float)(y - (height / 2.0)), width, height, item.Shape ?? group.Shape));
        }
    }

    // The size of the LED, else of its group, else one unit
    private static (float Width, float Height) GetSize(LedData led, LedData? group, Size unit)
        => (led.Width?.Resolve(unit.Width) ?? group?.Width?.Resolve(unit.Width) ?? unit.Width,
            led.Height?.Resolve(unit.Height) ?? group?.Height?.Resolve(unit.Height) ?? unit.Height);

    private ResolvedLed CreateLed(LedData led, float x, float y, float width, float height, (Shape Shape, string? Data)? shape)
    {
        // Every length is finite, but units and the sums of a group can exceed the range of a float
        if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(width) || !float.IsFinite(height))
            throw CreateError($"The position or size of the LED '{led.Id}' is too big.", led.IdOffset);

        return new ResolvedLed(new LedLayout
        {
            Id = led.Id!,
            Shape = shape?.Shape ?? Shape.Rectangle,
            ShapeData = shape?.Data,
            X = x,
            Y = y,
            Width = width,
            Height = height,
            Image = led.Image,
            Images = led.Images,
            CustomData = led.Data
        }, led.IdOffset);
    }

    #endregion

    #region Errors

    private LayoutException CreateError(string message, long offset)
    {
        (int line, int position) = GetLocation(offset);
        return new LayoutException(new LayoutError(message, _source, line, position));
    }

    private LayoutException CreateError(JsonException ex)
    {
        // The message of the reader ends with its own zero-based location
        string message = ex.Message;
        int locationIndex = message.IndexOf(" LineNumber:", StringComparison.Ordinal);
        if (locationIndex > 0)
            message = message[..locationIndex];

        (int line, int position) = ((ex.LineNumber != null) && (ex.BytePositionInLine != null))
                                       ? GetLocation(GetOffset(ex.LineNumber.Value, ex.BytePositionInLine.Value))
                                       : (0, 0);

        return new LayoutException(new LayoutError(message, _source, line, position), ex);
    }

    // The position counts characters, not UTF-8 bytes
    private (int line, int position) GetLocation(long offset)
    {
        ReadOnlySpan<byte> json = _json.Span;
        int end = (int)Math.Clamp(offset, 0, json.Length);

        // Built once, the locations of every LED are looked up
        _lineStarts ??= GetLineStarts(json);
        int index = Array.BinarySearch(_lineStarts, end);
        int line = index >= 0 ? index : (~index - 1);

        int position = 1;
        for (int i = _lineStarts[line]; i < end; i++)
            if ((json[i] & 0xC0) != 0x80)
                position++;

        return (line + 1, position);
    }

    private static int[] GetLineStarts(ReadOnlySpan<byte> json)
    {
        List<int> lineStarts = [0];
        for (int i = json.IndexOf((byte)'\n'); i >= 0;)
        {
            lineStarts.Add(i + 1);

            int next = json[(i + 1)..].IndexOf((byte)'\n');
            i = next < 0 ? -1 : (i + 1 + next);
        }

        return [.. lineStarts];
    }

    private long GetOffset(long line, long bytePositionInLine)
    {
        ReadOnlySpan<byte> json = _json.Span;

        long lineStart = 0;
        for (int i = 0; (i < json.Length) && (line > 0); i++)
            if (json[i] == '\n')
            {
                line--;
                lineStart = i + 1;
            }

        return lineStart + bytePositionInLine;
    }

    #endregion

    #endregion

    /// <summary>
    /// Represents a length in mm or in units.
    /// </summary>
    /// <remarks>
    /// The writer resolves units the same way to write only values that are read back exactly.
    /// </remarks>
    internal readonly record struct Length(float Value, bool IsUnits)
    {
        public float Resolve(float unit) => IsUnits ? (float)((double)Value * unit) : Value;
    }

    private readonly record struct ResolvedLed(LedLayout Layout, long Offset);

    private sealed class DeviceData
    {
        public string? Name { get; set; }
        public string? Description { get; set; }
        public string? Author { get; set; }
        public string? Vendor { get; set; }
        public string? Model { get; set; }
        public ImmutableArray<string> Models { get; set; } = [];
        public ImmutableArray<UsbId> UsbIds { get; set; } = [];
        public RGBDeviceType Type { get; set; }
        public Length? Width { get; set; }
        public long WidthOffset { get; set; }
        public Length? Height { get; set; }
        public long HeightOffset { get; set; }
        public Size? Unit { get; set; }
        public (Shape Shape, string? Data) Shape { get; set; } = (Core.Shape.Rectangle, null);
        public string? Image { get; set; }
        public ImmutableDictionary<string, string> Images { get; set; } = ImmutableDictionary<string, string>.Empty;
        public JsonElement? Data { get; set; }
        public List<EntryData> Leds { get; set; } = [];
        public Dictionary<KeyboardLayoutType, VariantData> Variants { get; set; } = [];
    }

    /// <summary>
    /// Represents an entry of 'leds', a single LED or a group.
    /// </summary>
    /// <remarks>
    /// The properties of a group are defaults for its LEDs, so they are read into <see cref="Led"/> as well.
    /// </remarks>
    private sealed class EntryData(long offset)
    {
        public long Offset { get; } = offset;
        public List<(string Name, long Offset)> Names { get; } = [];
        public string? Kind { get; set; }
        public LedData Led { get; } = new(offset);
        public Length? X { get; set; }
        public Length? Y { get; set; }
        public GroupData? Group { get; set; }
        public List<LedData>? Items { get; set; }
        public long ItemsOffset { get; set; }
        public string? First { get; set; }
        public long FirstOffset { get; set; }
        public int? Count { get; set; }
        public long CountOffset { get; set; }
    }

    /// <summary>
    /// Represents the header of a group, the object of 'row', 'column', 'grid' or 'ring'.
    /// </summary>
    /// <remarks>
    /// Only the properties of the kind of the group are set, the required ones are checked while reading.
    /// </remarks>
    private sealed class GroupData(long offset)
    {
        public long Offset { get; } = offset;
        public Length X { get; set; }
        public Length Y { get; set; }
        public int Columns { get; set; }
        public int Rows { get; set; }
        public (Length X, Length Y)? Pitch { get; set; }
        public string Order { get; set; } = ORDER_ROWS;
        public Length? Radius { get; set; }
        public double Start { get; set; }
        public double Span { get; set; } = 360;
        public string Direction { get; set; } = CLOCKWISE;
    }

    private sealed class LedData(long offset)
    {
        public long Offset { get; } = offset;
        public string? Id { get; private set; }
        public long IdOffset { get; private set; } = offset;
        public Length? Width { get; set; }
        public Length? Height { get; set; }
        public Length? Gap { get; set; }
        public long GapOffset { get; set; }
        public (Shape Shape, string? Data)? Shape { get; set; }
        public string? Image { get; set; }
        public ImmutableDictionary<string, string> Images { get; set; } = ImmutableDictionary<string, string>.Empty;
        public JsonElement? Data { get; set; }

        public void SetId(string id, long offset)
        {
            Id = id.Trim();
            IdOffset = offset;
        }
    }

    private sealed class VariantData(string name, long offset)
    {
        public string Name { get; } = name;
        public long Offset { get; } = offset;
        public List<EntryData> Leds { get; set; } = [];
        public List<(string Id, long Offset)> Removed { get; set; } = [];
        public string? Image { get; set; }
        public ImmutableDictionary<string, string> Images { get; set; } = ImmutableDictionary<string, string>.Empty;
    }
}
