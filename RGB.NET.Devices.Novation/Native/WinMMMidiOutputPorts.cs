using System;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using RGB.NET.Core;

namespace RGB.NET.Devices.Novation.Native;

/// <summary>
/// Represents the MIDI output ports of winmm.
/// </summary>
internal sealed unsafe class WinMMMidiOutputPorts : IMidiOutputPorts
{
    #region Methods

    /// <inheritdoc />
    /// <remarks>
    /// Ports whose capabilities cannot be read have an empty name.
    /// </remarks>
    public ImmutableArray<string> GetNames()
    {
        uint count = _WinMM.midiOutGetNumDevs();

        ImmutableArray<string>.Builder names = ImmutableArray.CreateBuilder<string>((int)count);
        for (uint i = 0; i < count; i++)
            names.Add(GetName(i) ?? string.Empty);

        return names.MoveToImmutable();
    }

    /// <inheritdoc />
    public string? GetInterfacePath(int index)
    {
        uint size = 0;
        if ((_WinMM.midiOutMessage(index, _WinMM.DRV_QUERYDEVICEINTERFACESIZE, (nint)(&size), 0) != _WinMM.MMSYSERR_NOERROR) || (size < sizeof(char))) return null;

        // The size is in bytes and contains the terminating null
        char[] path = new char[size / sizeof(char)];
        fixed (char* pathPtr = path)
            if (_WinMM.midiOutMessage(index, _WinMM.DRV_QUERYDEVICEINTERFACE, (nint)pathPtr, (nint)size) != _WinMM.MMSYSERR_NOERROR)
                return null;

        string result = ReadString(path);
        return result.Length == 0 ? null : result;
    }

    /// <inheritdoc />
    public IMidiOutput Open(int index, string name)
    {
        if ((index < 0) || (GetName((uint)index) != name)) throw new RGBDeviceException($"The MIDI port '{name}' is not at index {index} anymore.");

        uint result = _WinMM.midiOutOpen(out MidiOutHandle handle, (uint)index, 0, 0, _WinMM.CALLBACK_NULL);
        if (result != _WinMM.MMSYSERR_NOERROR)
        {
            handle.Dispose();
            throw new RGBDeviceException($"Failed to open the MIDI port '{name}': {GetErrorText(result)}");
        }

        return new Output(handle);
    }

    private static string? GetName(uint index)
    {
        _MidiOutCaps caps = default;
        if (_WinMM.midiOutGetDevCaps(index, &caps, (uint)sizeof(_MidiOutCaps)) != _WinMM.MMSYSERR_NOERROR) return null;

        return ReadString(new ReadOnlySpan<char>(caps.szPname, _MidiOutCaps.MAXPNAMELEN));
    }

    /// <summary>
    /// Gets the description of the specified error.
    /// </summary>
    /// <param name="result">The MMRESULT of a failed call.</param>
    /// <returns>The description.</returns>
    internal static string GetErrorText(uint result)
    {
        char* text = stackalloc char[_WinMM.MAXERRORLENGTH];
        return _WinMM.midiOutGetErrorText(result, text, _WinMM.MAXERRORLENGTH) == _WinMM.MMSYSERR_NOERROR
                   ? ReadString(new ReadOnlySpan<char>(text, _WinMM.MAXERRORLENGTH))
                   : $"MMRESULT {result}";
    }

    private static string ReadString(ReadOnlySpan<char> buffer)
    {
        int length = buffer.IndexOf('\0');
        return new string(length < 0 ? buffer : buffer[..length]);
    }

    #endregion

    private sealed class Output(MidiOutHandle handle) : IMidiOutput
    {
        #region Constants

        private static readonly TimeSpan SYSEX_TIMEOUT = TimeSpan.FromSeconds(1);

        #endregion

        #region Methods

        public uint Send(uint message) => _WinMM.midiOutShortMsg(handle, message);

        public uint SendSysEx(ReadOnlySpan<byte> message)
        {
            uint headerSize = (uint)sizeof(_MidiHdr);
            _MidiHdr* header = (_MidiHdr*)NativeMemory.AllocZeroed(headerSize + (nuint)message.Length);
            header->lpData = (byte*)(header + 1);
            header->dwBufferLength = (uint)message.Length;
            message.CopyTo(new Span<byte>(header->lpData, message.Length));

            uint result = _WinMM.midiOutPrepareHeader(handle, header, headerSize);
            if (result != _WinMM.MMSYSERR_NOERROR)
            {
                NativeMemory.Free(header);
                return result;
            }

            result = _WinMM.midiOutLongMsg(handle, header, headerSize);

            // The driver uses the message until it is sent
            long start = Stopwatch.GetTimestamp();
            uint unprepared;
            while (((unprepared = _WinMM.midiOutUnprepareHeader(handle, header, headerSize)) == _WinMM.MIDIERR_STILLPLAYING) && (Stopwatch.GetElapsedTime(start) < SYSEX_TIMEOUT))
                Thread.Sleep(1);

            if (unprepared == _WinMM.MIDIERR_STILLPLAYING)
            {
                _WinMM.midiOutReset(handle);
                unprepared = _WinMM.midiOutUnprepareHeader(handle, header, headerSize);
                result = _WinMM.MIDIERR_STILLPLAYING;
            }

            // Leaking it is better than freeing memory the driver still uses
            if (unprepared == _WinMM.MMSYSERR_NOERROR)
                NativeMemory.Free(header);

            return result;
        }

        public void Dispose() => handle.Dispose();

        #endregion
    }
}
