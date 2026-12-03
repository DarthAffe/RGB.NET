#pragma warning disable 649 // Field 'x' is never assigned
#pragma warning disable IDE1006 // Naming Styles

using System.Runtime.InteropServices;

namespace RGB.NET.Devices.Corsair.Native;

// ReSharper disable once InconsistentNaming
/// <summary>
/// iCUE-SDK: contains information about the event that was raised
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct _CorsairEvent
{
    /// <summary>
    /// iCUE-SDK: event identifier
    /// </summary>
    internal CorsairEventId id;

    /// <summary>
    /// iCUE-SDK: the data of the event, depending on its id
    /// </summary>
    internal void* data;
}
