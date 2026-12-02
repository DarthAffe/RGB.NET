// ReSharper disable InconsistentNaming
// ReSharper disable UnusedMember.Global
#pragma warning disable 1591

namespace RGB.NET.Devices.Corsair;

/// <summary>
/// iCUE-SDK: Contains a list of available corsair channel device types.
/// </summary>
public enum CorsairChannelDeviceType
{
    Invalid = 0,
    FanHD = 1,
    FanSP = 2,
    FanLL = 3,
    FanML = 4,
    FanQL = 5,
    EightLedSeriesFan = 6,
    Strip = 7,
    DAP = 8,
    Pump = 9,
    DRAM = 10,
    WaterBlock = 11,
    FanQX = 12,
};