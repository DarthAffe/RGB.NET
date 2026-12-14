using RGB.NET.Core;

namespace RGB.NET.Devices.Razer;

/// <summary>
/// Represents the Razer-specific data of a <see cref="HID.HidDeviceDefinition{TData}"/>.
/// </summary>
/// <param name="LedMapping">The mapping of the leds to the matrix locations of the device.</param>
/// <param name="Endpoint">The SDK endpoint used to drive the device.</param>
public sealed record RazerDeviceData(LedMapping<int> LedMapping, RazerEndpointType Endpoint);
