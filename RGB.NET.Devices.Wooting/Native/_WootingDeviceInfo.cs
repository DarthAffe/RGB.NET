#pragma warning disable IDE1006 // Naming Styles

using System.Runtime.InteropServices;

namespace RGB.NET.Devices.Wooting.Native;

// ReSharper disable once InconsistentNaming
/// <summary>
/// Wooting-SDK: contains information about the selected device (WOOTING_USB_META)
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct _WootingDeviceInfo
{
    #region Properties & Fields

    /// <summary>
    /// Wooting-SDK: 1 if the device is connected
    /// </summary>
    internal byte connected;

    /// <summary>
    /// Wooting-SDK: null-terminated model (like "Wooting Two HE")
    /// </summary>
    internal byte* model;

    /// <summary>
    /// Wooting-SDK: number of rows of the color matrix used by the device
    /// </summary>
    internal byte maxRows;

    /// <summary>
    /// Wooting-SDK: number of columns of the color matrix used by the device
    /// </summary>
    internal byte maxColumns;

    /// <summary>
    /// Wooting-SDK: highest LED index, 0 for devices without RGB
    /// </summary>
    internal byte ledIndexMax;

    /// <summary>
    /// Wooting-SDK: type of the device
    /// </summary>
    internal WootingDeviceType deviceType;

    /// <summary>
    /// Wooting-SDK: 1 if the device uses the v2 interface
    /// </summary>
    internal byte v2Interface;

    /// <summary>
    /// Wooting-SDK: physical layout of the device
    /// </summary>
    internal WootingLayoutType layout;

    /// <summary>
    /// Wooting-SDK: 1 if the device uses small packets
    /// </summary>
    internal byte usesSmallPackets;

    /// <summary>
    /// Wooting-SDK: 1 if the device uses multiple reports per update (newer SDKs only, it is padding in older ones)
    /// </summary>
    internal byte usesMultiReport;

    #endregion
}
