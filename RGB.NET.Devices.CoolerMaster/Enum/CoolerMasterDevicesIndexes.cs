// ReSharper disable InconsistentNaming
// ReSharper disable UnusedMember.Global

namespace RGB.NET.Devices.CoolerMaster;

/// <summary>
/// Contains a list of available device-indexes. The SDK addresses every device by its index, so there is at most one device per index.
/// </summary>
public enum CoolerMasterDevicesIndexes
{
    /// <summary>MasterKeys Pro L</summary>
    MasterKeys_L = 0,

    /// <summary>MasterKeys Pro S</summary>
    MasterKeys_S = 1,

    /// <summary>MasterKeys Pro L White</summary>
    MasterKeys_L_White = 2,

    /// <summary>MasterKeys Pro M White</summary>
    MasterKeys_M_White = 3,

    /// <summary>MasterMouse Pro L</summary>
    MasterMouse_L = 4,

    /// <summary>MasterMouse S</summary>
    MasterMouse_S = 5,

    /// <summary>MasterKeys Pro M</summary>
    MasterKeys_M = 6,

    /// <summary>MasterKeys Pro S White</summary>
    MasterKeys_S_White = 7,

    /// <summary>MM520</summary>
    MM520 = 8,

    /// <summary>MM530</summary>
    MM530 = 9,

    /// <summary>MasterKeys MK750</summary>
    MasterKeys_MK750 = 10,

    /// <summary>CK372</summary>
    CK372 = 11,

    /// <summary>CK550</summary>
    CK550 = 12,

    /// <summary>CK551</summary>
    CK551 = 13,

    /// <summary>MM830</summary>
    MM830 = 14,

    /// <summary>CK530</summary>
    CK530 = 15,

    /// <summary>MK850</summary>
    MK850 = 16,

    /// <summary>SK630</summary>
    SK630 = 17,

    /// <summary>SK650</summary>
    SK650 = 18,

    /// <summary>SK621</summary>
    SK621 = 19,

    /// <summary>MK730</summary>
    MK730 = 20,

    /// <summary>The device selected in the SDK. It is not used by RGB.NET.</summary>
    Default = 0xFFFF
}
