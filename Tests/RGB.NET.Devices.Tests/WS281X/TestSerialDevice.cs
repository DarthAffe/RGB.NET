using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using RGB.NET.Devices.WS281X;

namespace RGB.NET.Devices.Tests.WS281X;

/// <summary>
/// The serial ports the provider opens, the devices are found by the name of the port.
/// </summary>
internal sealed class TestSerialPorts
{
    #region Properties & Fields

    /// <summary>
    /// Gets the devices by their port.
    /// </summary>
    public ConcurrentDictionary<string, TestSerialDevice> Devices { get; } = new();

    #endregion

    #region Methods

    public ISerialConnection Open(string port, int baudRate, TimeSpan timeout)
        => Devices.TryGetValue(port, out TestSerialDevice device) ? device.Open(baudRate, timeout) : throw new FileNotFoundException($"The port '{port}' doesn't exist.");

    #endregion
}

/// <summary>
/// A controller on a serial port that answers every command with a prompt, instead of a real one. It answers right when it receives a command.
/// </summary>
internal abstract class TestSerialDevice
{
    #region Constants

    protected const byte PROMPT = (byte)'>';

    #endregion

    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly Queue<(byte Value, bool IsPrompt)> _output = new();
    private Connection _connection;
    private int _pendingPrompts;
    private bool _isBooting;
    private bool _isCheckSkipped;

    /// <summary>
    /// Gets or sets a value indicating whether the port exists. If it's unplugged the open connection fails.
    /// </summary>
    public bool IsPluggedIn
    {
        get { lock (_lock) return field; }
        set { lock (_lock) field = value; }
    } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the controller stopped answering.
    /// </summary>
    public bool IsHung
    {
        get { lock (_lock) return field; }
        set { lock (_lock) field = value; }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the controller restarts when the port is opened. Its boot prompt arrives together with the first answer.
    /// </summary>
    public bool PromptsOnBoot { get; set; }

    /// <summary>
    /// Gets a value indicating whether the port is open.
    /// </summary>
    public bool IsOpen => Read(() => (_connection != null) && !_connection.IsDisposed);

    /// <summary>
    /// Gets the number of times the port was opened.
    /// </summary>
    public int OpenCount { get { lock (_lock) return field; } private set; }

    /// <summary>
    /// Gets the baud rate the port was opened with.
    /// </summary>
    public int BaudRate { get; private set; }

    /// <summary>
    /// Gets the timeout the port was opened with.
    /// </summary>
    public TimeSpan Timeout { get; private set; }

    /// <summary>
    /// Gets the number of commands sent before the prompt of the one before was read.
    /// </summary>
    public int ProtocolViolations { get { lock (_lock) return field; } private set; }

    #endregion

    #region Methods

    internal ISerialConnection Open(int baudRate, TimeSpan timeout)
    {
        lock (_lock)
        {
            if (!IsPluggedIn) throw new FileNotFoundException("The port doesn't exist.");

            OpenCount++;
            BaudRate = baudRate;
            Timeout = timeout;

            _output.Clear();
            _pendingPrompts = 0;
            _isBooting = PromptsOnBoot;
            OnOpened();

            _connection = new Connection(this);
            return _connection;
        }
    }

    /// <summary>
    /// Resets the state of the protocol when the port is opened.
    /// </summary>
    protected virtual void OnOpened() { }

    /// <summary>
    /// Handles a received byte. It's called under the lock.
    /// </summary>
    protected abstract void Receive(byte value);

    /// <summary>
    /// Counts a violation if the command starting now is sent before the last prompt was read.
    /// </summary>
    protected void CheckPrompt()
    {
        // the boot prompt arrives right before the answer to the first command
        if (_isCheckSkipped)
        {
            _isCheckSkipped = false;
            return;
        }

        if (_pendingPrompts > 0)
            ProtocolViolations++;
    }

    protected void Answer(params ReadOnlySpan<byte> data)
    {
        if (IsHung) return;

        foreach (byte value in data)
            _output.Enqueue((value, false));
    }

    protected void Prompt()
    {
        if (IsHung) return;

        _output.Enqueue((PROMPT, true));
        _pendingPrompts++;
    }

    /// <summary>
    /// Runs the specified action under the lock, for reading the state of the protocol.
    /// </summary>
    protected T Read<T>(Func<T> read)
    {
        lock (_lock)
            return read();
    }

    private void Check(Connection connection)
    {
        if (connection.IsDisposed) throw new InvalidOperationException("The port is closed.");
        if ((connection != _connection) || !IsPluggedIn) throw new IOException("The device was removed.");
    }

    private void DiscardInBuffer(Connection connection)
    {
        lock (_lock)
        {
            Check(connection);

            _output.Clear();
            _pendingPrompts = 0;
        }
    }

    private byte ReadByte(Connection connection)
    {
        lock (_lock)
        {
            Check(connection);
            if (!_output.TryDequeue(out (byte Value, bool IsPrompt) output)) throw new TimeoutException("The controller didn't answer.");

            if (output.IsPrompt)
                _pendingPrompts--;

            return output.Value;
        }
    }

    private void Write(Connection connection, ReadOnlySpan<byte> data)
    {
        lock (_lock)
        {
            Check(connection);

            foreach (byte value in data)
            {
                if (_isBooting)
                {
                    _isBooting = false;
                    _isCheckSkipped = true;
                    Prompt();
                }

                Receive(value);
            }
        }
    }

    #endregion

    private sealed class Connection(TestSerialDevice device) : ISerialConnection
    {
        public bool IsDisposed { get; private set; }

        public TimeSpan ReadTimeout { get; set; }

        public void DiscardInBuffer() => device.DiscardInBuffer(this);

        public byte ReadByte() => device.ReadByte(this);

        public void Write(byte[] buffer, int offset, int count) => device.Write(this, buffer.AsSpan(offset, count));

        public void Dispose() => IsDisposed = true;
    }
}

/// <summary>
/// An Arduino running the 'RGB.NET_Arduino' sketch.
/// </summary>
internal sealed class TestArduino : TestSerialDevice
{
    #region Properties & Fields

    private readonly List<byte[][]> _shows = [];
    private readonly List<(int Channel, int Length)> _channelWrites = [];
    private byte[][] _leds = [];
    private int _channel;
    private int _offset;
    private int _remaining;

    /// <summary>
    /// Gets or sets the number of LEDs of every channel, as configured in the sketch.
    /// </summary>
    public int[] LedCounts { get; set; }

    /// <summary>
    /// Gets the colors of all channels every time they were shown.
    /// </summary>
    public byte[][][] Shows => Read(() => _shows.ToArray());

    /// <summary>
    /// Gets the channel and the number of color bytes of every set command.
    /// </summary>
    public (int Channel, int Length)[] ChannelWrites => Read(() => _channelWrites.ToArray());

    #endregion

    #region Constructors

    public TestArduino(params int[] ledCounts)
    {
        this.LedCounts = ledCounts;
        OnOpened();
    }

    #endregion

    #region Methods

    protected override void OnOpened()
    {
        // the sketch starts with black LEDs
        _leds = Array.ConvertAll(LedCounts, x => new byte[x * 3]);
        _remaining = 0;
    }

    protected override void Receive(byte value)
    {
        if (_remaining > 0)
        {
            _leds[_channel - 1][_offset++] = value;
            if (--_remaining == 0)
            {
                _channelWrites.Add((_channel, _offset));
                Prompt();
            }

            return;
        }

        CheckPrompt();

        int channel = value >> 4;
        int command = value & 0x0F;
        if (channel == 0)
        {
            switch (command)
            {
                case 0x01:
                    Answer((byte)LedCounts.Length);
                    Prompt();
                    break;

                case 0x02:
                    _shows.Add(Array.ConvertAll(_leds, x => (byte[])x.Clone()));
                    Prompt();
                    break;

                case 0x0F:
                    Prompt();
                    break;
            }
        }
        else if (channel <= LedCounts.Length)
        {
            switch (command)
            {
                case 0x01:
                    Answer((byte)LedCounts[channel - 1]);
                    Prompt();
                    break;

                case 0x02:
                    _channel = channel;
                    _offset = 0;
                    _remaining = LedCounts[channel - 1] * 3;
                    if (_remaining == 0)
                    {
                        _channelWrites.Add((channel, 0));
                        Prompt();
                    }

                    break;
            }
        }
    }

    #endregion
}

/// <summary>
/// A controller running the 'RGB.NET_Bitwizard_compatible' sketch.
/// </summary>
internal sealed class TestBitwizard : TestSerialDevice
{
    #region Properties & Fields

    private readonly StringBuilder _line = new();
    private readonly List<string> _commands = [];

    /// <summary>
    /// Gets every command that wasn't empty.
    /// </summary>
    public string[] Commands => Read(() => _commands.ToArray());

    #endregion

    #region Methods

    protected override void OnOpened() => _line.Clear();

    protected override void Receive(byte value)
    {
        if (_line.Length == 0)
            CheckPrompt();

        if ((value != '\r') && (value != '\n'))
        {
            _line.Append((char)value);
            return;
        }

        if (_line.Length > 0)
            _commands.Add(_line.ToString());

        _line.Clear();
        Prompt();
        Answer("\r\n"u8);
    }

    #endregion
}
