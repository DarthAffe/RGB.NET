namespace RGB.NET.Devices.OpenRGB;

/// <summary>
/// Represents the ids of the packets of the OpenRGB SDK protocol the provider uses.
/// </summary>
internal enum OpenRGBCommand : uint
{
    RequestControllerCount = 0,
    RequestControllerData = 1,
    RequestProtocolVersion = 40,
    SetClientName = 50,
    DeviceListUpdated = 100,
    UpdateLeds = 1050,
    UpdateMode = 1101
}
