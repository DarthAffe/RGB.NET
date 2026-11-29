#pragma warning disable 649 // Field 'x' is never assigned
#pragma warning disable IDE1006 // Naming Styles

using System.Runtime.InteropServices;

namespace RGB.NET.Devices.Corsair.Native;

// ReSharper disable once InconsistentNaming
/// <summary>
/// iCUE-SDK: contains information about device
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct _CorsairDeviceInfo
{
    /// <summary>
    /// iCUE-SDK: enum describing device type
    /// </summary>
    internal CorsairDeviceType type;

    /// <summary>
    /// iCUE-SDK: null terminated string that contains unique device identifier
    /// </summary>
    internal _CorsairString id;

    /// <summary>
    /// iCUE-SDK: null terminated string that contains device serial number. Can be empty, if serial number is not available for the device
    /// </summary>
    internal _CorsairString serial;

    /// <summary>
    /// iCUE-SDK: null terminated string that contains device model (like “K95RGB”)
    /// </summary>
    internal _CorsairString model;

    /// <summary>
    /// iCUE-SDK: number of controllable LEDs on the device
    /// </summary>
    internal int ledCount;

    /// <summary>
    /// iCUE-SDK: number of channels controlled by the device
    /// </summary>
    internal int channelCount;
}
