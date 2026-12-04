namespace RGB.NET.Devices.LIFX;

/// <summary>
/// Represents the types of the messages of the LIFX LAN protocol the provider uses.
/// </summary>
internal enum LifxMessageType : ushort
{
    GetService = 2,
    StateService = 3,
    GetLabel = 23,
    StateLabel = 25,
    GetVersion = 32,
    StateVersion = 33,
    SetColor = 102,
    SetLightPower = 117,
    StateUnhandled = 223,
    SetColorZones = 501,
    GetColorZones = 502,
    StateZone = 503,
    StateMultiZone = 506,
    SetMultiZoneEffect = 508,
    SetExtendedColorZones = 510,
    GetExtendedColorZones = 511,
    StateExtendedColorZones = 512,
    GetDeviceChain = 701,
    StateDeviceChain = 702,
    Set64 = 715,
    CopyFrameBuffer = 716,
    SetTileEffect = 719
}
