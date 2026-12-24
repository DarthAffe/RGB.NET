#pragma warning disable IDE1006 // Naming Styles
// ReSharper disable InconsistentNaming
// ReSharper disable NotAccessedField.Global

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace RGB.NET.Devices.Novation.Native;

/// <summary>
/// Represents the MIDIHDR structure of winmm.
/// </summary>
/// <remarks>
/// The headers of winmm pack it without padding.
/// </remarks>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal unsafe struct _MidiHdr
{
    internal byte* lpData;
    internal uint dwBufferLength;
    internal uint dwBytesRecorded;
    internal nuint dwUser;
    internal uint dwFlags;
    internal _MidiHdr* lpNext;
    internal nuint reserved;
    internal uint dwOffset;
    internal _Reserved dwReserved;

    [InlineArray(8)]
    internal struct _Reserved
    {
        private nuint _value;
    }
}
