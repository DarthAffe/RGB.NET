using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.IO;
using RGB.NET.Core;
using RGB.NET.HID;

namespace RGB.NET.Devices.SteelSeries;

/// <summary>
/// Contains the HID-definitions for SteelSeries-devices.
/// </summary>
/// <remarks>
/// <para>The definitions are JSON files. Besides the ids, type and model every device has its led mapping and the device type of the GameSense API:</para>
/// <code>
/// {
///   "format": 1,
///   "vendorId": "0x1038",
///   "devices": [
///     { "productId": "0x1234", "type": "Mouse", "model": "New Mouse", "ledMapping": "MouseThreeZone", "deviceType": "ThreeZone" },
///     { "productId": "0x1235", "type": "Mouse", "model": "Other Mouse", "ledMapping": { "Mouse1": "ZoneOne", "Mouse2": "ZoneTwo" }, "deviceType": "TwoZone" }
///   ]
/// }
/// </code>
/// <para>
/// The led mapping is one of <see cref="LedMappings"/> by its name or maps the LED ids to <see cref="SteelSeriesLedId"/>s by their name.
/// The device type is a <see cref="SteelSeriesDeviceType"/>.
/// </para>
/// </remarks>
public static class SteelSeriesDeviceDefinitions
{
    #region Constants

    /// <summary>
    /// The HID vendor id of SteelSeries.
    /// </summary>
    public const int VENDOR_ID = 0x1038;

    private const string RESOURCE = "RGB.NET.Devices.SteelSeries.SteelSeriesDeviceDefinitions.json";

    private const string LED_MAPPING = "ledMapping";
    private const string DEVICE_TYPE = "deviceType";

    private static readonly FrozenDictionary<string, LedMapping<SteelSeriesLedId>> LED_MAPPINGS = new Dictionary<string, LedMapping<SteelSeriesLedId>>
    {
        [nameof(LedMappings.KeyboardMappingUk)] = LedMappings.KeyboardMappingUk,
        [nameof(LedMappings.KeyboardTklMappingUk)] = LedMappings.KeyboardTklMappingUk,
        [nameof(LedMappings.KeyboardNotebookMappingUk)] = LedMappings.KeyboardNotebookMappingUk,
        [nameof(LedMappings.KeyboardMSIGE78Mapping)] = LedMappings.KeyboardMSIGE78Mapping,
        [nameof(LedMappings.KeyboardTenZone)] = LedMappings.KeyboardTenZone,
        [nameof(LedMappings.MouseOneZone)] = LedMappings.MouseOneZone,
        [nameof(LedMappings.MouseTwoZone)] = LedMappings.MouseTwoZone,
        [nameof(LedMappings.MouseThreeZone)] = LedMappings.MouseThreeZone,
        [nameof(LedMappings.MouseEightZone)] = LedMappings.MouseEightZone,
        [nameof(LedMappings.MouseTenZone)] = LedMappings.MouseTenZone,
        [nameof(LedMappings.HeadsetTwoZone)] = LedMappings.HeadsetTwoZone,
        [nameof(LedMappings.MousepadTwoZone)] = LedMappings.MousepadTwoZone,
        [nameof(LedMappings.MousepadTwelveZone)] = LedMappings.MousepadTwelveZone,
        [nameof(LedMappings.MonitorOnehundredandthreeZone)] = LedMappings.MonitorOnehundredandthreeZone,
        [nameof(LedMappings.SpeakerFourZone)] = LedMappings.SpeakerFourZone
    }.ToFrozenDictionary(StringComparer.Ordinal);

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the definitions of all known SteelSeries-devices.
    /// </summary>
    /// <remarks>
    /// They are embedded into the provider.
    /// </remarks>
    public static HidDeviceDefinitions<SteelSeriesDeviceData> Default { get; } = LoadDefault();

    #endregion

    #region Methods

    /// <summary>
    /// Loads definitions from the specified JSON file.
    /// </summary>
    /// <remarks>
    /// Use <see cref="HidDeviceDefinitions{TData}.With"/> to add them to the <see cref="Default"/> ones.
    /// </remarks>
    /// <param name="path">The path to the JSON file.</param>
    /// <returns>The definitions.</returns>
    /// <exception cref="HidDefinitionException">The file is not valid. The error contains the file, line and position.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static HidDeviceDefinitions<SteelSeriesDeviceData> Load(string path) => HidDeviceDefinitionsLoader.Load(path, ReadData);

    /// <summary>
    /// Loads definitions from the specified stream.
    /// </summary>
    /// <remarks>
    /// Use <see cref="HidDeviceDefinitions{TData}.With"/> to add them to the <see cref="Default"/> ones.
    /// </remarks>
    /// <param name="stream">The stream containing the UTF-8 encoded JSON.</param>
    /// <param name="sourceName">The file or source name used in errors.</param>
    /// <returns>The definitions.</returns>
    /// <exception cref="HidDefinitionException">The stream does not contain valid definitions. The error contains the line and position.</exception>
    public static HidDeviceDefinitions<SteelSeriesDeviceData> Load(Stream stream, string? sourceName = null) => HidDeviceDefinitionsLoader.Load(stream, ReadData, sourceName);

    private static HidDeviceDefinitions<SteelSeriesDeviceData> LoadDefault()
    {
        using Stream stream = typeof(SteelSeriesDeviceDefinitions).Assembly.GetManifestResourceStream(RESOURCE)
                           ?? throw new InvalidOperationException($"The embedded definitions '{RESOURCE}' are missing.");

        return Load(stream, RESOURCE);
    }

    private static SteelSeriesDeviceData ReadData(HidDefinitionProperties properties)
        => new(properties.GetMapping(LED_MAPPING, LED_MAPPINGS, static (HidDefinitionValue value, out SteelSeriesLedId key) => value.TryGetEnum(out key)),
               properties.GetEnum<SteelSeriesDeviceType>(DEVICE_TYPE));

    #endregion
}
