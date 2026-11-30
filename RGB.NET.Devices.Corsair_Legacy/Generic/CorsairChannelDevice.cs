namespace RGB.NET.Devices.CorsairLegacy;

/// <summary>
/// Represents a device connected to a channel of a DIY-device.
/// </summary>
/// <param name="Type">The type of the device.</param>
/// <param name="LedCount">The number of LEDs of the device.</param>
internal readonly record struct CorsairChannelDevice(CorsairChannelDeviceType Type, int LedCount);
