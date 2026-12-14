#pragma warning disable 649 // Field 'x' is never assigned
#pragma warning disable IDE1006 // Naming Styles

using System.Runtime.InteropServices;

namespace RGB.NET.Devices.Corsair.Native;

// ReSharper disable once InconsistentNaming
/// <summary>
/// iCUE-SDK: contains led id and position of led
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct _CorsairLedPosition
{
    /// <summary>
    /// iCUE-SDK: unique identifier of led
    /// </summary>
    internal CorsairLedId id;

    /// <summary>
    /// iCUE-SDK: for keyboards, mice, mousemats, headset stands and memory modules values are in mm, for DIY-devices, headsets and coolers values are in logical units
    /// </summary>
    internal double cx;

    /// <summary>
    /// iCUE-SDK: see <see cref="cx"/>
    /// </summary>
    internal double cy;
}
