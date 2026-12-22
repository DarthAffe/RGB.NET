using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using RGB.NET.Core;
using RGB.NET.HID;

namespace RGB.NET.Devices.Logitech;

/// <summary>
/// Contains the HID-definitions for Logitech-devices.
/// </summary>
/// <remarks>
/// <para>The definitions are JSON files. Besides the ids, type and model every device names the kind of data the SDK drives it with:</para>
/// <code>
/// {
///   "format": 1,
///   "vendorId": "0x046D",
///   "devices": [
///     { "productId": "0x1234", "type": "Keyboard", "model": "New Keyboard", "kind": "PerKey" },
///     { "productId": "0x1235", "type": "Mouse", "model": "New Mouse", "kind": "Zones", "zoneType": "Mouse", "zones": 2 },
///     { "productId": "0x1236", "type": "Headset", "model": "New Headset", "kind": "PerDevice" },
///     { "productId": "0x1237", "type": "Keypad", "model": "New Keypad", "kind": "PerKey", "ledMapping": { "Keypad1": "G_1", "Keypad2": "G_2" } }
///   ]
/// }
/// </code>
/// <para>
/// The kind is <c>PerKey</c> (<see cref="LogitechPerKeyData"/>), <c>Zones</c> (<see cref="LogitechZoneData"/>) or <c>PerDevice</c> (<see cref="LogitechPerDeviceData"/>).
/// Zone devices have a <see cref="LogitechDeviceType"/> as zone type, the number of zones and optionally the first zone as <c>zoneOffset</c>.
/// The led mapping follows from the kind and the zone type. PerKey devices can have a led mapping of their own, it maps the LED ids to <see cref="LogitechLedId"/>s by their name.
/// </para>
/// </remarks>
public static class LogitechDeviceDefinitions
{
    #region Constants

    /// <summary>
    /// The HID vendor id of Logitech.
    /// </summary>
    public const int VENDOR_ID = 0x046D;

    private const string WIRED_RESOURCE = "RGB.NET.Devices.Logitech.LogitechDeviceDefinitions.json";
    private const string WIRELESS_RESOURCE = "RGB.NET.Devices.Logitech.LogitechWirelessDeviceDefinitions.json";

    private const string KIND = "kind";
    private const string ZONE_TYPE = "zoneType";
    private const string ZONES = "zones";
    private const string ZONE_OFFSET = "zoneOffset";
    private const string LED_MAPPING = "ledMapping";

    private const string KIND_PER_KEY = "PerKey";
    private const string KIND_ZONES = "Zones";
    private const string KIND_PER_DEVICE = "PerDevice";

    private static readonly LogitechPerKeyData PER_KEY = new(LedMappings.PerKey);
    private static readonly LogitechPerDeviceData PER_DEVICE = new(LedMappings.Device);

    private static readonly FrozenDictionary<string, LedMapping<LogitechLedId>> PER_KEY_MAPPINGS
        = new Dictionary<string, LedMapping<LogitechLedId>> { [nameof(LedMappings.PerKey)] = LedMappings.PerKey }.ToFrozenDictionary(StringComparer.Ordinal);

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the definitions of all known wired Logitech-devices.
    /// </summary>
    /// <remarks>
    /// They are embedded into the provider.
    /// Some receivers are defined as the device they come with, they are asked for their wireless devices as well, see <see cref="LogitechDeviceProviderOptions.ReceiverProductIds"/>.
    /// </remarks>
    public static HidDeviceDefinitions<LogitechDeviceData> Default { get; } = LoadEmbedded(WIRED_RESOURCE);

    /// <summary>
    /// Gets the definitions of all known wireless Logitech-devices.
    /// </summary>
    /// <remarks>
    /// Their product id is the one their Lightspeed receiver reports for them.
    /// They are embedded into the provider.
    /// </remarks>
    public static HidDeviceDefinitions<LogitechDeviceData> Wireless { get; } = LoadEmbedded(WIRELESS_RESOURCE);

    /// <summary>
    /// Gets the product ids of all known Lightspeed receivers.
    /// </summary>
    public static ImmutableArray<int> Receivers { get; } = [0xC539, 0xC53A, 0xC541, 0xC545, 0xC547, 0xC54D];

    #endregion

    #region Methods

    /// <summary>
    /// Loads definitions from the specified JSON file.
    /// </summary>
    /// <remarks>
    /// Use <see cref="HidDeviceDefinitions{TData}.With"/> to add them to the <see cref="Default"/> or <see cref="Wireless"/> ones.
    /// </remarks>
    /// <param name="path">The path to the JSON file.</param>
    /// <returns>The definitions.</returns>
    /// <exception cref="HidDefinitionException">The file is not valid. The error contains the file, line and position.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static HidDeviceDefinitions<LogitechDeviceData> Load(string path) => HidDeviceDefinitionsLoader.Load(path, ReadData);

    /// <summary>
    /// Loads definitions from the specified stream.
    /// </summary>
    /// <remarks>
    /// Use <see cref="HidDeviceDefinitions{TData}.With"/> to add them to the <see cref="Default"/> or <see cref="Wireless"/> ones.
    /// </remarks>
    /// <param name="stream">The stream containing the UTF-8 encoded JSON.</param>
    /// <param name="sourceName">The file or source name used in errors.</param>
    /// <returns>The definitions.</returns>
    /// <exception cref="HidDefinitionException">The stream does not contain valid definitions. The error contains the line and position.</exception>
    public static HidDeviceDefinitions<LogitechDeviceData> Load(Stream stream, string? sourceName = null) => HidDeviceDefinitionsLoader.Load(stream, ReadData, sourceName);

    private static HidDeviceDefinitions<LogitechDeviceData> LoadEmbedded(string resource)
    {
        using Stream stream = typeof(LogitechDeviceDefinitions).Assembly.GetManifestResourceStream(resource)
                           ?? throw new InvalidOperationException($"The embedded definitions '{resource}' are missing.");

        return Load(stream, resource);
    }

    private static LogitechDeviceData ReadData(HidDefinitionProperties properties)
        => properties.GetString(KIND) switch
        {
            KIND_PER_KEY => properties.Contains(LED_MAPPING)
                                ? new LogitechPerKeyData(properties.GetMapping(LED_MAPPING, PER_KEY_MAPPINGS, static (HidDefinitionValue value, out LogitechLedId key) => value.TryGetEnum(out key)))
                                : PER_KEY,
            KIND_ZONES => ReadZones(properties),
            KIND_PER_DEVICE => PER_DEVICE,
            string kind => throw properties.CreateError(KIND, $"'{kind}' is not a valid value of '{KIND}'. Valid values are: {KIND_PER_KEY}, {KIND_ZONES}, {KIND_PER_DEVICE}.")
        };

    private static LogitechZoneData ReadZones(HidDefinitionProperties properties)
    {
        LogitechDeviceType zoneType = properties.GetEnum<LogitechDeviceType>(ZONE_TYPE);

        int zones = properties.GetInt32(ZONES);
        if (zones < 1) throw properties.CreateError(ZONES, "A zone device needs at least one zone.");

        int zoneOffset = properties.GetInt32(ZONE_OFFSET, 0);
        if (zoneOffset < 0) throw properties.CreateError(ZONE_OFFSET, "The first zone cannot be negative.");

        LogitechZoneData data = new(GetZoneMapping(zoneType), zoneType, zones, zoneOffset);
        if (LogitechDeviceProviderOptions.GetError(data) is { } error) throw properties.CreateError(ZONES, $"The device {error}.");

        return data;
    }

    private static LedMapping<int> GetZoneMapping(LogitechDeviceType zoneType)
        => zoneType switch
        {
            LogitechDeviceType.Keyboard => LedMappings.ZoneKeyboard,
            LogitechDeviceType.Mouse => LedMappings.ZoneMouse,
            LogitechDeviceType.Headset => LedMappings.ZoneHeadset,
            LogitechDeviceType.Mousemat => LedMappings.ZoneMousepad,
            _ => LedMappings.ZoneSpeaker
        };

    #endregion
}
