#pragma warning disable IDE1006 // Naming Styles

using System.Runtime.InteropServices;

namespace RGB.NET.Devices.CorsairLegacy.Native;

// ReSharper disable once InconsistentNaming
/// <summary>
/// CUE-SDK: contains information about channels of the DIY-devices.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct _CorsairChannelsInfo
{
    #region Properties & Fields

    /// <summary>
    /// CUE-SDK: number of channels controlled by the device
    /// </summary>
    internal int channelsCount;

    /// <summary>
    /// CUE-SDK: array containing information about each separate channel of the DIY-device.
    /// Index of the channel in the array is same as index of the channel on the DIY-device.
    /// </summary>
    internal _CorsairChannelInfo* channels;

    #endregion
}
