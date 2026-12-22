#pragma warning disable IDE1006 // Naming Styles
// ReSharper disable InconsistentNaming
// ReSharper disable IdentifierTypo

using System.Runtime.InteropServices;

namespace RGB.NET.Devices.Novation.Native;

/// <summary>
/// Contains the MIDI output functions of winmm.
/// </summary>
internal static unsafe partial class _WinMM
{
    #region Constants

    private const string LIBRARY = "winmm.dll";

    internal const uint MMSYSERR_NOERROR = 0;
    internal const uint MMSYSERR_BADDEVICEID = 2;
    internal const uint MMSYSERR_INVALHANDLE = 5;
    internal const uint MMSYSERR_NODRIVER = 6;
    internal const uint MIDIERR_STILLPLAYING = 65;
    internal const uint MIDIERR_NODEVICE = 68;

    internal const uint CALLBACK_NULL = 0;

    internal const uint DRV_QUERYDEVICEINTERFACE = 0x0800 + 12;
    internal const uint DRV_QUERYDEVICEINTERFACESIZE = 0x0800 + 13;

    internal const int MAXERRORLENGTH = 256;

    #endregion

    #region Methods

    [LibraryImport(LIBRARY)]
    internal static partial uint midiOutGetNumDevs();

    [LibraryImport(LIBRARY, EntryPoint = "midiOutGetDevCapsW")]
    internal static partial uint midiOutGetDevCaps(nuint uDeviceID, _MidiOutCaps* pmoc, uint cbmoc);

    [LibraryImport(LIBRARY)]
    internal static partial uint midiOutOpen(out MidiOutHandle phmo, uint uDeviceID, nint dwCallback, nint dwInstance, uint fdwOpen);

    [LibraryImport(LIBRARY)]
    internal static partial uint midiOutShortMsg(MidiOutHandle hmo, uint dwMsg);

    [LibraryImport(LIBRARY)]
    internal static partial uint midiOutPrepareHeader(MidiOutHandle hmo, _MidiHdr* pmh, uint cbmh);

    [LibraryImport(LIBRARY)]
    internal static partial uint midiOutLongMsg(MidiOutHandle hmo, _MidiHdr* pmh, uint cbmh);

    [LibraryImport(LIBRARY)]
    internal static partial uint midiOutUnprepareHeader(MidiOutHandle hmo, _MidiHdr* pmh, uint cbmh);

    [LibraryImport(LIBRARY)]
    internal static partial uint midiOutReset(MidiOutHandle hmo);

    [LibraryImport(LIBRARY)]
    internal static partial uint midiOutClose(nint hmo);

    // The device id can be used as handle to query the device interface
    [LibraryImport(LIBRARY)]
    internal static partial uint midiOutMessage(nint hmo, uint uMsg, nint dw1, nint dw2);

    [LibraryImport(LIBRARY, EntryPoint = "midiOutGetErrorTextW")]
    internal static partial uint midiOutGetErrorText(uint mmrError, char* pszText, uint cchText);

    #endregion
}
