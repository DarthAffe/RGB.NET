using RGB.NET.Core;

namespace RGB.NET.Devices.SteelSeries;

/// <summary>
/// Represents the SteelSeries-specific data of a <see cref="HID.HidDeviceDefinition{TData}"/>.
/// </summary>
/// <param name="LedMapping">The mapping of the leds to the zones of the device.</param>
/// <param name="DeviceType">The device type the GameSense API addresses the device with.</param>
public sealed record SteelSeriesDeviceData(LedMapping<SteelSeriesLedId> LedMapping, SteelSeriesDeviceType DeviceType);
