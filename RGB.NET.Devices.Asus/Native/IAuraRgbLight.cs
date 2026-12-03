#pragma warning disable IDE1006 // Naming Styles
// ReSharper disable InconsistentNaming
// ReSharper disable UnusedMember.Global

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace RGB.NET.Devices.Asus.Native;

/// <summary>
/// Aura-SDK: a light of a device.
/// </summary>
[GeneratedComInterface]
[Guid("9AF6260E-4311-417D-B3EF-B85A34CF3244")]
internal partial interface IAuraRgbLight : IDispatch
{
    byte get_Red();

    void put_Red(byte value);

    byte get_Green();

    void put_Green(byte value);

    byte get_Blue();

    void put_Blue(byte value);

    [return: MarshalAs(UnmanagedType.BStr)]
    string get_Name();

    uint get_Color();

    void put_Color(uint value);
}
