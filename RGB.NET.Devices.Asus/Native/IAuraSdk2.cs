#pragma warning disable IDE1006 // Naming Styles
// ReSharper disable InconsistentNaming
// ReSharper disable UnusedMember.Global

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace RGB.NET.Devices.Asus.Native;

/// <summary>
/// Aura-SDK: the SDK that can hand the control back to Aura.
/// </summary>
[GeneratedComInterface]
[Guid("EE69DBAE-33FF-4E45-B378-01797A59852D")]
internal partial interface IAuraSdk2 : IAuraSdk
{
    void ReleaseControl(uint reserve);
}
