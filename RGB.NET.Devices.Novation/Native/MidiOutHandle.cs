using Microsoft.Win32.SafeHandles;

namespace RGB.NET.Devices.Novation.Native;

/// <summary>
/// Represents an opened winmm MIDI output port.
/// </summary>
internal sealed class MidiOutHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="MidiOutHandle"/> class.
    /// </summary>
    /// <remarks>
    /// Used by the interop to return opened ports.
    /// </remarks>
    public MidiOutHandle()
        : base(true)
    { }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override bool ReleaseHandle() => _WinMM.midiOutClose(handle) == _WinMM.MMSYSERR_NOERROR;

    #endregion
}
