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
/// <para>The definitions are JSON files. Besides the ids, type and model every device names its led mapping and the device type of the GameSense API:</para>
/// <code>
/// {
///   "vendorId": "0x1038",
///   "devices": [
///     { "productId": "0x1234", "type": "Mouse", "model": "New Mouse", "ledMapping": "MouseThreeZone", "deviceType": "ThreeZone" }
///   ]
/// }
/// </code>
/// <para>The led mappings are the ones of <see cref="LedMappings"/> by their name, the device type is a <see cref="SteelSeriesDeviceType"/>.</para>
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

    // the names the definitions reference the led mappings by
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
    /// Gets the definitions of all known SteelSeries-devices. They are embedded into the provider.
    /// </summary>
    public static HidDeviceDefinitions<SteelSeriesDeviceData> Default { get; } = LoadDefault();

    #endregion

    #region Methods

    /// <summary>
    /// Loads definitions from the specified JSON file, for example to add them to the <see cref="Default"/> ones with <see cref="HidDeviceDefinitions{TData}.With"/>.
    /// </summary>
    /// <param name="path">The path to the JSON file.</param>
    /// <returns>The definitions.</returns>
    /// <exception cref="HidDefinitionException">The file isn't valid. The error contains the file, line and position.</exception>
    /// <exception cref="IOException">The file can't be read.</exception>
    public static HidDeviceDefinitions<SteelSeriesDeviceData> Load(string path) => HidDeviceDefinitionsLoader.Load(path, ReadData);

    /// <summary>
    /// Loads definitions from the specified stream, for example to add them to the <see cref="Default"/> ones with <see cref="HidDeviceDefinitions{TData}.With"/>.
    /// </summary>
    /// <param name="stream">The stream containing the UTF-8 encoded JSON.</param>
    /// <param name="sourceName">The file or source name used in errors.</param>
    /// <returns>The definitions.</returns>
    /// <exception cref="HidDefinitionException">The stream doesn't contain valid definitions. The error contains the line and position.</exception>
    public static HidDeviceDefinitions<SteelSeriesDeviceData> Load(Stream stream, string? sourceName = null) => HidDeviceDefinitionsLoader.Load(stream, ReadData, sourceName);

    private static HidDeviceDefinitions<SteelSeriesDeviceData> LoadDefault()
    {
        using Stream stream = typeof(SteelSeriesDeviceDefinitions).Assembly.GetManifestResourceStream(RESOURCE)
                           ?? throw new InvalidOperationException($"The embedded definitions '{RESOURCE}' are missing.");

        return Load(stream, RESOURCE);
    }

    private static SteelSeriesDeviceData ReadData(HidDefinitionProperties properties)
        => new(properties.GetValue(LED_MAPPING, LED_MAPPINGS), properties.GetEnum<SteelSeriesDeviceType>(DEVICE_TYPE));

    #endregion
}
