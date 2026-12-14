#pragma warning disable IDE1006 // Naming Styles
// ReSharper disable InconsistentNaming
// ReSharper disable UnusedMember.Global

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace RGB.NET.Devices.Asus.Native;

/// <summary>
/// Aura-SDK: the lights of a device.
/// </summary>
[GeneratedComInterface]
[Guid("003065BC-B562-454E-ADCB-A9B70042D486")]
internal partial interface IAuraRgbLightCollection : IDispatch
{
    // The enumerator is not used, the items are read by their index
    nint get__NewEnum();

    int get_Count();

    IAuraRgbLight get_Item(int index);
}
