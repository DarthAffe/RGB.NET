using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Unicode;
using RGB.NET.Core;

namespace RGB.NET.HID;

/// <summary>
/// Reads <see cref="HidDeviceDefinitions{TData}"/> from JSON.
/// </summary>
/// <remarks>
/// Errors contain the line and position they are found at.
/// </remarks>
internal sealed class HidDeviceDefinitionsReader
{
    #region Constants

    private const int MAX_ID = 0xFFFF;

    /// <summary>
    /// The version of the format this reader reads.
    /// </summary>
    internal const int FORMAT = 1;

    private const string SCHEMA = "$schema";
    private const string FORMAT_NAME = "format";
    private const string VENDOR_ID = "vendorId";
    private const string PRODUCT_ID = "productId";
    private const string TYPE = "type";
    private const string MODEL = "model";
    private const string DEVICES = "devices";

    private static ReadOnlySpan<byte> BOM => [0xEF, 0xBB, 0xBF];

    private static readonly JsonReaderOptions OPTIONS = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    #endregion

    #region Properties & Fields

    private readonly ReadOnlyMemory<byte> _json;
    private readonly string? _source;

    #endregion

    #region Constructors

    private HidDeviceDefinitionsReader(ReadOnlyMemory<byte> json, string? source)
    {
        this._json = json.Span.StartsWith(BOM) ? json[BOM.Length..] : json;
        this._source = source;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Reads the definitions from the specified JSON.
    /// </summary>
    /// <typeparam name="TData">The type of the provider-specific data.</typeparam>
    /// <param name="json">The UTF-8 encoded JSON.</param>
    /// <param name="source">The file or source name used in errors.</param>
    /// <param name="readData">Reads the provider-specific data of a device from its properties.</param>
    /// <returns>The definitions.</returns>
    /// <exception cref="HidDefinitionException">The JSON is not valid.</exception>
    internal static HidDeviceDefinitions<TData> Read<TData>(ReadOnlyMemory<byte> json, string? source, Func<HidDefinitionProperties, TData> readData)
        => new HidDeviceDefinitionsReader(json, source).Read(readData);

    private HidDeviceDefinitions<TData> Read<TData>(Func<HidDefinitionProperties, TData> readData)
    {
        (Id? fileVendorId, List<Device> devices) = ReadFile();

        List<HidDeviceDefinition<TData>> definitions = new(devices.Count);
        HashSet<(int, int)> ids = [];
        foreach (Device device in devices)
        {
            Id vendorId = device.VendorId ?? fileVendorId ?? throw CreateError($"The device has no '{VENDOR_ID}' and the file does not have one for all devices.", device.Offset);
            if (!ids.Add((vendorId.Value, device.ProductId.Value)))
                throw CreateError($"The device {vendorId.Value:X4}:{device.ProductId.Value:X4} is defined more than once.", device.ProductId.Offset);

            HidDefinitionProperties properties = new(this, device.Offset, device.Properties);
            TData data = readData(properties);
            properties.ThrowIfNotRead();

            definitions.Add(new HidDeviceDefinition<TData>(vendorId.Value, device.ProductId.Value, device.Type, device.Model, data));
        }

        return new HidDeviceDefinitions<TData>(definitions);
    }

    private (Id? vendorId, List<Device> devices) ReadFile()
    {
        // The reader only checks the text it decodes, so a file in another encoding would fail somewhere later
        int invalidOffset = FindInvalidUtf8(_json.Span);
        if (invalidOffset >= 0) throw CreateError("The definitions are not saved as UTF-8.", invalidOffset);

        try
        {
            Utf8JsonReader reader = new(_json.Span, OPTIONS);

            if (!reader.Read() || (reader.TokenType != JsonTokenType.StartObject)) throw CreateError("The definitions have to be an object.", reader.TokenStartIndex);

            Id? vendorId = null;
            List<Device>? devices = null;
            HashSet<string> names = [];
            while (Next(ref reader) == JsonTokenType.PropertyName)
            {
                (string name, long nameOffset) = ReadName(ref reader, names);
                Next(ref reader);

                switch (name)
                {
                    // Only for editors
                    case SCHEMA:
                        ReadString(ref reader, name);
                        break;

                    case FORMAT_NAME:
                        ReadFormat(ref reader);
                        break;

                    case VENDOR_ID:
                        vendorId = ReadId(ref reader, name);
                        break;

                    case DEVICES:
                        devices = ReadDevices(ref reader);
                        break;

                    default:
                        throw CreateError($"Unknown property '{name}'.", nameOffset);
                }
            }

            if (devices == null) throw CreateError($"The definitions have no '{DEVICES}'.", 0);

            // The reader throws if anything but comments follows
            reader.Read();

            return (vendorId, devices);
        }
        catch (JsonException ex)
        {
            throw CreateError(ex);
        }
    }

    private void ReadFormat(ref Utf8JsonReader reader)
    {
        if ((reader.TokenType != JsonTokenType.Number) || !reader.TryGetInt32(out int format) || (format < FORMAT))
            throw CreateError($"'{FORMAT_NAME}' has to be {FORMAT}.", reader.TokenStartIndex);

        if (format > FORMAT)
            throw CreateError($"The definitions have the format {format}, but this version of RGB.NET only reads format {FORMAT}. Update RGB.NET to load them.", reader.TokenStartIndex);
    }

    private List<Device> ReadDevices(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.StartArray) throw CreateError($"'{DEVICES}' has to be an array.", reader.TokenStartIndex);

        List<Device> devices = [];
        while (Next(ref reader) != JsonTokenType.EndArray)
            devices.Add(ReadDevice(ref reader));

        return devices;
    }

    private Device ReadDevice(ref Utf8JsonReader reader)
    {
        long offset = reader.TokenStartIndex;
        if (reader.TokenType != JsonTokenType.StartObject) throw CreateError("A device has to be an object.", offset);

        Id? vendorId = null;
        Id? productId = null;
        RGBDeviceType? type = null;
        string? model = null;
        Dictionary<string, HidDefinitionProperties.Property> properties = new(StringComparer.Ordinal);

        HashSet<string> names = [];
        while (Next(ref reader) == JsonTokenType.PropertyName)
        {
            (string name, long nameOffset) = ReadName(ref reader, names);
            Next(ref reader);

            switch (name)
            {
                case VENDOR_ID:
                    vendorId = ReadId(ref reader, name);
                    break;

                case PRODUCT_ID:
                    productId = ReadId(ref reader, name);
                    break;

                case TYPE:
                    type = ReadDeviceType(ref reader);
                    break;

                case MODEL:
                    model = ReadString(ref reader, name);
                    if (string.IsNullOrWhiteSpace(model)) throw CreateError($"'{MODEL}' cannot be empty.", reader.TokenStartIndex);
                    break;

                default:
                    if (reader.TokenType == JsonTokenType.StartObject)
                        properties[name] = new HidDefinitionProperties.Property(name, nameOffset, JsonTokenType.StartObject, string.Empty, reader.TokenStartIndex, ReadEntries(ref reader));
                    else if (reader.TokenType is JsonTokenType.String or JsonTokenType.Number or JsonTokenType.True or JsonTokenType.False)
                        properties[name] = new HidDefinitionProperties.Property(name, nameOffset, reader.TokenType, GetText(ref reader), reader.TokenStartIndex);
                    else
                        throw CreateError($"'{name}' has to be a string, a number, a bool or an object.", reader.TokenStartIndex);
                    break;
            }
        }

        if (productId == null) throw CreateError($"The device has no '{PRODUCT_ID}'.", offset);
        if (type == null) throw CreateError($"The device has no '{TYPE}'.", offset);
        if (model == null) throw CreateError($"The device has no '{MODEL}'.", offset);

        return new Device(offset, vendorId, productId.Value, type.Value, model, properties);
    }

    // The values of an object property, like an inline led mapping
    private List<HidDefinitionValue> ReadEntries(ref Utf8JsonReader reader)
    {
        List<HidDefinitionValue> entries = [];
        HashSet<string> names = [];
        while (Next(ref reader) == JsonTokenType.PropertyName)
        {
            (string name, long nameOffset) = ReadName(ref reader, names);
            Next(ref reader);

            if (reader.TokenType is not (JsonTokenType.String or JsonTokenType.Number))
                throw CreateError($"'{name}' has to be a string or a number.", reader.TokenStartIndex);

            entries.Add(new HidDefinitionValue(name, nameOffset, reader.TokenType, GetText(ref reader), reader.TokenStartIndex));
        }

        return entries;
    }

    // Numbers and bools keep their text as written
    private string GetText(ref Utf8JsonReader reader) => reader.TokenType == JsonTokenType.String ? GetString(ref reader) : Encoding.UTF8.GetString(reader.ValueSpan);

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

    private static int FindInvalidUtf8(ReadOnlySpan<byte> json)
    {
        if (Utf8.IsValid(json)) return -1;

        int offset = 0;
        while (Rune.DecodeFromUtf8(json[offset..], out _, out int consumed) == OperationStatus.Done)
            offset += consumed;

        return offset;
    }

    private (string name, long offset) ReadName(ref Utf8JsonReader reader, HashSet<string> names)
    {
        string name = GetString(ref reader);
        if (!names.Add(name)) throw CreateError($"The property '{name}' is defined more than once.", reader.TokenStartIndex);

        return (name, reader.TokenStartIndex);
    }

    private Id ReadId(ref Utf8JsonReader reader, string name)
    {
        long offset = reader.TokenStartIndex;
        string? text = reader.TokenType switch
        {
            JsonTokenType.String => GetString(ref reader),
            JsonTokenType.Number => Encoding.UTF8.GetString(reader.ValueSpan),
            _ => null
        };

        if ((text == null) || !TryParseInteger(reader.TokenType, text, out int id) || (id < 0) || (id > MAX_ID))
            throw CreateError($"'{name}' has to be an integer from 0 to 65535 or a hex string from \"0x0000\" to \"0xFFFF\".", offset);

        return new Id(id, offset);
    }

    private RGBDeviceType ReadDeviceType(ref Utf8JsonReader reader)
    {
        string text = ReadString(ref reader, TYPE);
        if (TryParseEnum(text, out RGBDeviceType type) && (BitOperations.PopCount((uint)type) == 1)) return type;

        List<string> names = [];
        foreach (RGBDeviceType value in Enum.GetValues<RGBDeviceType>())
            if (BitOperations.PopCount((uint)value) == 1)
                names.Add(value.ToString());

        throw CreateError($"'{text}' is not a device type. Valid types are: {string.Join(", ", names)}.", reader.TokenStartIndex);
    }

    private string ReadString(ref Utf8JsonReader reader, string name)
    {
        if (reader.TokenType != JsonTokenType.String) throw CreateError($"'{name}' has to be a string.", reader.TokenStartIndex);

        return GetString(ref reader);
    }

    private JsonTokenType Next(ref Utf8JsonReader reader)
    {
        if (!reader.Read()) throw CreateError("The file ends unexpectedly.", _json.Length);

        return reader.TokenType;
    }

    /// <summary>
    /// Parses an integer that is either a number or a hex string like "0x1F".
    /// </summary>
    /// <param name="type">The type of the JSON value.</param>
    /// <param name="text">The string or the text of the number.</param>
    /// <param name="value">The parsed value.</param>
    /// <returns><c>true</c> if the value is an integer; otherwise, <c>false</c>.</returns>
    internal static bool TryParseInteger(JsonTokenType type, string text, out int value)
    {
        if (type == JsonTokenType.Number) return int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);

        // Parsed unsigned, "0xFFFFFFFF" would be -1 as an int
        if ((type == JsonTokenType.String) && (text.Length > 2) && text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
         && uint.TryParse(text.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint hex) && (hex <= int.MaxValue))
        {
            value = (int)hex;
            return true;
        }

        value = 0;
        return false;
    }

    /// <summary>
    /// Parses the exact name of a member of an enum.
    /// </summary>
    /// <remarks>
    /// Numbers, combined flags, other casing and whitespace are not allowed.
    /// </remarks>
    /// <typeparam name="TEnum">The type of the enum.</typeparam>
    /// <param name="text">The name.</param>
    /// <param name="value">The parsed value.</param>
    /// <returns><c>true</c> if the text is the name of a member; otherwise, <c>false</c>.</returns>
    internal static bool TryParseEnum<TEnum>(string text, out TEnum value)
        where TEnum : struct, Enum
    {
        if (Array.IndexOf(Enum.GetNames<TEnum>(), text) >= 0) return Enum.TryParse(text, false, out value);

        value = default;
        return false;
    }

    /// <summary>
    /// Creates an error at the specified byte offset of the JSON.
    /// </summary>
    /// <param name="message">The description of the error.</param>
    /// <param name="offset">The byte offset.</param>
    /// <returns>The exception to throw.</returns>
    internal HidDefinitionException CreateError(string message, long offset)
    {
        (int line, int position) = GetLocation(offset);
        return new HidDefinitionException(new HidDefinitionError(message, _source, line, position));
    }

    private HidDefinitionException CreateError(JsonException ex)
    {
        // The message of the reader ends with its own zero-based location
        string message = ex.Message;
        int locationIndex = message.IndexOf(" LineNumber:", StringComparison.Ordinal);
        if (locationIndex > 0)
            message = message[..locationIndex];

        (int line, int position) = ((ex.LineNumber != null) && (ex.BytePositionInLine != null))
                                       ? GetLocation(GetOffset(ex.LineNumber.Value, ex.BytePositionInLine.Value))
                                       : (0, 0);

        return new HidDefinitionException(new HidDefinitionError(message, _source, line, position), ex);
    }

    // The position counts characters, not UTF-8 bytes
    private (int line, int position) GetLocation(long offset)
    {
        ReadOnlySpan<byte> json = _json.Span;
        offset = Math.Clamp(offset, 0, json.Length);

        int line = 1;
        int lineStart = 0;
        for (int i = 0; i < offset; i++)
            if (json[i] == '\n')
            {
                line++;
                lineStart = i + 1;
            }

        int position = 1;
        for (int i = lineStart; i < offset; i++)
            if ((json[i] & 0xC0) != 0x80)
                position++;

        return (line, position);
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

    private readonly record struct Id(int Value, long Offset);

    private sealed record Device(long Offset, Id? VendorId, Id ProductId, RGBDeviceType Type, string Model, Dictionary<string, HidDefinitionProperties.Property> Properties);
}
