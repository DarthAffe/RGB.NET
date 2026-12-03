#pragma warning disable IDE1006 // Naming Styles
// ReSharper disable InconsistentNaming
// ReSharper disable UnusedMember.Global

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace RGB.NET.Devices.Asus.Native;

/// <summary>
/// Aura-SDK: the devices found by an enumeration.
/// </summary>
[GeneratedComInterface]
[Guid("87FC56AB-99CA-4FD3-B561-2EEDD719DA57")]
internal partial interface IAuraSyncDeviceCollection : IDispatch
{
    // The enumerator is not used, the items are read by their index
    nint get__NewEnum();

    int get_Count();

    IAuraSyncDevice get_Item(int index);
}
