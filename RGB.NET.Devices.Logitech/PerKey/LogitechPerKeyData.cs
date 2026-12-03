using RGB.NET.Core;

namespace RGB.NET.Devices.Logitech;

/// <inheritdoc />
/// <summary>
/// Represents the data of a device the SDK drives key by key.
/// </summary>
/// <param name="LedMapping">The mapping of the leds to the keys of the SDK.</param>
public sealed record LogitechPerKeyData(LedMapping<LogitechLedId> LedMapping) : LogitechDeviceData;
