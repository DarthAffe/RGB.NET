#pragma warning disable IDE1006 // Naming Styles
// ReSharper disable InconsistentNaming
// ReSharper disable UnusedMember.Global

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace RGB.NET.Devices.Asus.Native;

/// <summary>
/// Aura-SDK: the keys of a keyboard.
/// </summary>
[GeneratedComInterface]
[Guid("81C61F82-4DA0-4081-BDDE-108E1FCDDA7F")]
internal partial interface IAuraRgbKeyCollection : IDispatch
{
    // The enumerator is not used, the items are read by their index
    nint get__NewEnum();

    int get_Count();

    IAuraRgbKey get_Item(int index);
}
