using RGB.NET.Core;

namespace RGB.NET.Devices.Logitech;

/// <inheritdoc />
/// <summary>
/// Represents the data of a device the SDK drives with a single color.
/// </summary>
/// <param name="LedMapping">The mapping of the single led of the device.</param>
public sealed record LogitechPerDeviceData(LedMapping<int> LedMapping) : LogitechDeviceData;
