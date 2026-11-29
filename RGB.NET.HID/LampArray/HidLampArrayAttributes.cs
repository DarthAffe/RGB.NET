using System;

namespace RGB.NET.HID;

/// <summary>
/// Represents the attributes a HID LampArray reports about itself.
/// </summary>
/// <param name="Kind">The kind of the device.</param>
/// <param name="LampCount">The number of lamps of the device.</param>
/// <param name="WidthInMicrometers">The width of the bounding box of all lamps in micrometers.</param>
/// <param name="HeightInMicrometers">The height of the bounding box of all lamps in micrometers.</param>
/// <param name="DepthInMicrometers">The depth of the bounding box of all lamps in micrometers.</param>
/// <param name="MinUpdateInterval">The minimum time between two updates the device supports.</param>
public readonly record struct HidLampArrayAttributes(LampArrayKind Kind, int LampCount, int WidthInMicrometers, int HeightInMicrometers, int DepthInMicrometers, TimeSpan MinUpdateInterval);
