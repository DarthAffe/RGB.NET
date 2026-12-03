#pragma warning disable IDE1006 // Naming Styles
// ReSharper disable InconsistentNaming
// ReSharper disable UnusedMember.Global

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace RGB.NET.Devices.Asus.Native;

/// <summary>
/// Aura SDK: a device.
/// </summary>
[GeneratedComInterface]
[Guid("6A30D789-F5DA-4F26-BF09-6DFB9DEDF91E")]
internal partial interface IAuraSyncDevice : IDispatch
{
    IAuraRgbLightCollection get_Lights();

    uint get_Type();

    [return: MarshalAs(UnmanagedType.BStr)]
    string get_Name();

    uint get_Width();

    uint get_Height();

    void Apply();
}
