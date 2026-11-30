#pragma warning disable IDE1006 // Naming Styles
// ReSharper disable InconsistentNaming
// ReSharper disable NotAccessedField.Global

using System.Runtime.InteropServices;

namespace RGB.NET.Devices.Novation.Native;

/// <summary>
/// Represents the MIDIOUTCAPSW structure of winmm.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct _MidiOutCaps
{
    internal const int MAXPNAMELEN = 32;

    internal ushort wMid;
    internal ushort wPid;
    internal uint vDriverVersion;
    internal fixed char szPname[MAXPNAMELEN];
    internal ushort wTechnology;
    internal ushort wVoices;
    internal ushort wNotes;
    internal ushort wChannelMask;
    internal uint dwSupport;
}
