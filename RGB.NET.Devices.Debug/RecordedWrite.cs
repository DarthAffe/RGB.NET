using HPPH;

namespace RGB.NET.Devices.Debug;

/// <summary>
/// Represents a LED written to a simulated device.
/// </summary>
/// <param name="WriteNumber">The number of the write to the device, starting at 1. All LEDs sent together have the same number.</param>
/// <param name="Slot">The slot of the LED on its device.</param>
/// <param name="Color">The color the LED was set to.</param>
public readonly record struct RecordedWrite(int WriteNumber, int Slot, ColorBGRA Color);
