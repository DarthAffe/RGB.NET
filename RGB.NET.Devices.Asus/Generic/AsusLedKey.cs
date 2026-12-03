namespace RGB.NET.Devices.Asus;

/// <summary>
/// Represents the key the ASUS SDK addresses a LED with.
/// </summary>
/// <param name="Type">The collection of the device the LED is part of.</param>
/// <param name="Id">The key code for <see cref="AsusLedType.Key"/>, the index in the lights of the device for <see cref="AsusLedType.Light"/>.</param>
public readonly record struct AsusLedKey(AsusLedType Type, int Id);
