#pragma warning disable IDE1006 // Naming Styles
// ReSharper disable InconsistentNaming
// ReSharper disable UnusedMember.Global

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace RGB.NET.Devices.Asus.Native;

/// <summary>
/// Aura SDK: a keyboard, its keys are addressed by their code.
/// </summary>
[GeneratedComInterface]
[Guid("87B03DD6-59E6-44F5-8772-56A7494F9900")]
internal partial interface IAuraSyncKeyboard : IAuraSyncDevice
{
    IAuraRgbLight get_Key(ushort keyCode);

    IAuraRgbKeyCollection get_Keys();
}
