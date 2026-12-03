using System;

namespace RGB.NET.HID;

/// <summary>
/// Represents the ways HID-devices are detected that are not part of the definitions of a provider. Defined devices always use their definition.
/// </summary>
[Flags]
public enum HidDetectionModes
{
    /// <summary>
    /// Only defined devices are loaded.
    /// </summary>
    None = 0,

    /// <summary>
    /// Devices are detected by the HID LampArray (Windows Dynamic Lighting) they describe themselves with.
    /// </summary>
    LampArray = 1 << 0,

    /// <summary>
    /// Devices are detected by rules of the provider, for example by the range their product id is in.
    /// It is used if the device has no LampArray or its kind does not tell the provider enough.
    /// </summary>
    ProductId = 1 << 1,

    /// <summary>
    /// All ways are used.
    /// </summary>
    All = LampArray | ProductId
}
