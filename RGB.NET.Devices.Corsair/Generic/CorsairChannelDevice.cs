namespace RGB.NET.Devices.Corsair;

/// <summary>
/// Represents a device connected to a channel of an iCUE device.
/// </summary>
/// <param name="Type">The type of the device.</param>
/// <param name="LedCount">The number of LEDs of the device.</param>
internal readonly record struct CorsairChannelDevice(CorsairChannelDeviceType Type, int LedCount);
