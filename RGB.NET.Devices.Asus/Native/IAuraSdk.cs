#pragma warning disable IDE1006 // Naming Styles
// ReSharper disable InconsistentNaming
// ReSharper disable UnusedMember.Global

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace RGB.NET.Devices.Asus.Native;

/// <summary>
/// Aura SDK: the SDK, created as the AuraSdk class.
/// </summary>
[GeneratedComInterface]
[Guid("3CED2297-27BD-492C-9934-D1D153B0FAC1")]
internal partial interface IAuraSdk : IDispatch
{
    IAuraSyncDeviceCollection Enumerate(uint devType);

    void SwitchMode();
}
