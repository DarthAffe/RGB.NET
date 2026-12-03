#pragma warning disable IDE1006 // Naming Styles
// ReSharper disable InconsistentNaming
// ReSharper disable UnusedMember.Global

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace RGB.NET.Devices.Asus.Native;

/// <summary>
/// Aura SDK: a key of a keyboard.
/// </summary>
[GeneratedComInterface]
[Guid("95E6C828-6DE4-441E-873A-C44AE850F3A2")]
internal partial interface IAuraRgbKey : IAuraRgbLight
{
    ushort get_Code();

    int get_X();

    int get_Y();
}
