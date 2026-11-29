using RGB.NET.Core;

namespace RGB.NET.Devices.PicoPi;

/// <summary>
/// Represents the PicoPi-specific data of a <see cref="HID.HidDeviceDefinition{TData}"/>.
/// </summary>
/// <param name="LedMapping">The mapping of the leds to their offset on a channel.</param>
public sealed record PicoPiDeviceData(LedMapping<int> LedMapping);
