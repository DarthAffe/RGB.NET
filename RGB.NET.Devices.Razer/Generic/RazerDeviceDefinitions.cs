using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.IO;
using RGB.NET.Core;
using RGB.NET.HID;

namespace RGB.NET.Devices.Razer;

/// <summary>
/// Contains the HID-definitions for Razer-devices.
/// </summary>
/// <remarks>
/// <para>The definitions are JSON files. Besides the ids, type and model every device names its led mapping and endpoint:</para>
/// <code>
/// {
///   "vendorId": "0x1532",
///   "devices": [
///     { "productId": "0x1234", "type": "Mouse", "model": "New Mouse", "ledMapping": "Mouse", "endpoint": "Mouse" }
///   ]
/// }
/// </code>
/// <para>The led mappings are the ones of <see cref="LedMappings"/> by their name, the endpoint is a single <see cref="RazerEndpointType"/>.</para>
/// </remarks>
public static class RazerDeviceDefinitions
{
    #region Constants

    /// <summary>
    /// The HID vendor id of Razer.
    /// </summary>
    public const int VENDOR_ID = 0x1532;

    private const string RESOURCE = "RGB.NET.Devices.Razer.RazerDeviceDefinitions.json";

    private const string LED_MAPPING = "ledMapping";
    private const string ENDPOINT = "endpoint";

    private static readonly FrozenDictionary<string, LedMapping<int>> LED_MAPPINGS = new Dictionary<string, LedMapping<int>>
    {
        [nameof(LedMappings.Keyboard)] = LedMappings.Keyboard,
        [nameof(LedMappings.Blade)] = LedMappings.Blade,
        [nameof(LedMappings.BlackWidowV4LowProfileHyperSpeed)] = LedMappings.BlackWidowV4LowProfileHyperSpeed,
        [nameof(LedMappings.Mouse)] = LedMappings.Mouse,
        [nameof(LedMappings.Mousepad)] = LedMappings.Mousepad,
        [nameof(LedMappings.Headset)] = LedMappings.Headset,
        [nameof(LedMappings.Keypad)] = LedMappings.Keypad,
        [nameof(LedMappings.ChromaLink)] = LedMappings.ChromaLink
    }.ToFrozenDictionary(StringComparer.Ordinal);

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the definitions of all known Razer-devices.
    /// </summary>
    /// <remarks>
    /// They are embedded into the provider.
    /// </remarks>
    public static HidDeviceDefinitions<RazerDeviceData> Default { get; } = LoadDefault();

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
    public static HidDeviceDefinitions<RazerDeviceData> Load(string path) => HidDeviceDefinitionsLoader.Load(path, ReadData);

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
    public static HidDeviceDefinitions<RazerDeviceData> Load(Stream stream, string? sourceName = null) => HidDeviceDefinitionsLoader.Load(stream, ReadData, sourceName);

    private static HidDeviceDefinitions<RazerDeviceData> LoadDefault()
    {
        using Stream stream = typeof(RazerDeviceDefinitions).Assembly.GetManifestResourceStream(RESOURCE)
                           ?? throw new InvalidOperationException($"The embedded definitions '{RESOURCE}' are missing.");

        return Load(stream, RESOURCE);
    }

    private static RazerDeviceData ReadData(HidDefinitionProperties properties)
    {
        LedMapping<int> ledMapping = properties.GetValue(LED_MAPPING, LED_MAPPINGS);

        RazerEndpointType endpoint = properties.GetEnum<RazerEndpointType>(ENDPOINT);
        if (!RazerDeviceProviderOptions.IsSingleEndpoint(endpoint)) throw properties.CreateError(ENDPOINT, $"A device needs exactly one endpoint, '{endpoint}' is not one.");

        return new RazerDeviceData(ledMapping, endpoint);
    }

    #endregion
}
