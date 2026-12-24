using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using RGB.NET.Core;
using RGB.NET.Devices.Novation;

namespace RGB.NET.Devices.Tests.Novation;

/// <summary>
/// The MIDI output ports of the system. Only plugged in ports are listed, so the indexes of the others move like they do in winmm.
/// </summary>
internal sealed class TestMidiPorts : IMidiOutputPorts
{
    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly List<TestMidiPort> _ports = [];

    #endregion

    #region Methods

    public TestMidiPort Add(string name, string interfacePath = null, int index = -1)
    {
        TestMidiPort port = new(name, interfacePath);
        lock (_lock)
            _ports.Insert(index < 0 ? _ports.Count : index, port);

        return port;
    }

    private TestMidiPort[] GetPluggedIn()
    {
        lock (_lock)
            return [.. _ports.Where(x => x.IsPluggedIn)];
    }

    public ImmutableArray<string> GetNames() => [.. GetPluggedIn().Select(x => x.Name)];

    public string GetInterfacePath(int index) => GetPluggedIn()[index].InterfacePath;

    public IMidiOutput Open(int index, string name)
    {
        TestMidiPort[] ports = GetPluggedIn();
        if ((index >= ports.Length) || (ports[index].Name != name)) throw new RGBDeviceException($"The MIDI port '{name}' is not at index {index} anymore.");

        return ports[index].Open();
    }

    #endregion
}

/// <summary>
/// A MIDI output port recording the messages sent to it.
/// </summary>
internal sealed class TestMidiPort(string name, string interfacePath)
{
    #region Constants

    private const uint MMSYSERR_INVALHANDLE = 5;
    private const uint MIDIERR_NODEVICE = 68;

    #endregion

    #region Properties & Fields

    private readonly Lock _lock = new();
    private int _openOutputs;

    public string Name { get; } = name;
    public string InterfacePath { get; } = interfacePath;

    public volatile bool IsPluggedIn = true;

    // Another application has opened the port
    public volatile bool IsUsed;

    public int OpenCount { get; private set; }

    // The number of times the port was not opened because it is used
    public int RefusedCount { get; private set; }

    public bool IsOpen
    {
        get
        {
            lock (_lock)
                return _openOutputs > 0;
        }
    }

    private readonly List<uint> _messages = [];
    public uint[] Messages
    {
        get
        {
            lock (_lock)
                return [.. _messages];
        }
    }

    // The system exclusive messages with the number of short messages sent before them
    private readonly List<(int position, string message)> _sysEx = [];
    public (int position, string message)[] SysEx
    {
        get
        {
            lock (_lock)
                return [.. _sysEx];
        }
    }

    // The result of the next system exclusive messages
    public volatile uint SysExResult;

    #endregion

    #region Methods

    public IMidiOutput Open()
    {
        lock (_lock)
        {
            if (IsUsed || (_openOutputs > 0))
            {
                RefusedCount++;
                throw new RGBDeviceException($"Failed to open the MIDI port '{Name}': The specified device is already in use.");
            }

            _openOutputs++;
            OpenCount++;
            return new Output(this);
        }
    }

    public void ClearMessages()
    {
        lock (_lock)
        {
            _messages.Clear();
            _sysEx.Clear();
        }
    }

    /// <summary>
    /// Gets the last velocity sent per status and number.
    /// </summary>
    public Dictionary<(byte status, byte number), byte> GetVelocities()
    {
        Dictionary<(byte status, byte number), byte> velocities = [];
        foreach (uint message in Messages)
            velocities[((byte)message, (byte)(message >> 8))] = (byte)(message >> 16);

        return velocities;
    }

    private uint Send(uint message)
    {
        if (!IsPluggedIn) return MIDIERR_NODEVICE;

        lock (_lock)
            _messages.Add(message);

        return 0;
    }

    private uint SendSysEx(ReadOnlySpan<byte> message)
    {
        if (!IsPluggedIn) return MIDIERR_NODEVICE;
        if (SysExResult != 0) return SysExResult;

        lock (_lock)
            _sysEx.Add((_messages.Count, Convert.ToHexString(message)));

        return 0;
    }

    private void Close()
    {
        lock (_lock)
            _openOutputs--;
    }

    #endregion

    private sealed class Output(TestMidiPort port) : IMidiOutput
    {
        #region Properties & Fields

        private bool _isDisposed;

        #endregion

        #region Methods

        public uint Send(uint message) => _isDisposed ? MMSYSERR_INVALHANDLE : port.Send(message);

        public uint SendSysEx(ReadOnlySpan<byte> message) => _isDisposed ? MMSYSERR_INVALHANDLE : port.SendSysEx(message);

        public void Dispose()
        {
            if (_isDisposed) return;

            _isDisposed = true;
            port.Close();
        }

        #endregion
    }
}
