using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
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
        => Devices.TryGetValue(port, out TestSerialDevice device) ? device.Open(baudRate, timeout) : throw new FileNotFoundException($"The port '{port}' does not exist.");

    #endregion
}

/// <summary>
/// A device on a serial port, instead of a real one. It answers right when it receives something, a read waits up to its timeout for an answer.
/// </summary>
internal abstract class TestSerialDevice : IDisposable
{
    #region Properties & Fields

    private readonly object _lock = new();
    private readonly Queue<byte> _output = new();
    private Connection _connection;

    /// <summary>
    /// Gets or sets a value indicating whether the port exists. If it is unplugged the open connection fails.
    /// </summary>
    public bool IsPluggedIn
    {
        get { lock (_lock) return field; }
        set { lock (_lock) field = value; }
    } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the device stopped answering.
    /// </summary>
    public bool IsHung
    {
        get { lock (_lock) return field; }
        set { lock (_lock) field = value; }
    }

    /// <summary>
    /// Gets a value indicating whether the port is open.
    /// </summary>
    public bool IsOpen
    {
        get
        {
            lock (_lock)
                return (_connection != null) && !_connection.IsDisposed;
        }
    }

    /// <summary>
    /// Gets the number of times the port was opened.
    /// </summary>
    public int OpenCount { get { lock (_lock) return field; } private set; }

    /// <summary>
    /// Gets the baud rate the port was opened with.
    /// </summary>
    public int BaudRate { get { lock (_lock) return field; } private set; }

    /// <summary>
    /// Gets the time a write may take on the open connection.
    /// </summary>
    public TimeSpan WriteTimeout
    {
        get
        {
            lock (_lock)
                return _connection.WriteTimeout;
        }
    }

    #endregion

    #region Methods

    internal ISerialConnection Open(int baudRate, TimeSpan timeout)
    {
        lock (_lock)
        {
            if (!IsPluggedIn) throw new FileNotFoundException("The port does not exist.");

            OpenCount++;
            BaudRate = baudRate;

            _output.Clear();
            OnOpened();

            _connection = new Connection(this, timeout) { WriteTimeout = timeout };
            return _connection;
        }
    }

    /// <summary>
    /// Restarts the device when the port is opened, like most Arduinos do. It is called under the lock.
    /// </summary>
    protected virtual void OnOpened() { }

    /// <summary>
    /// Handles received data. It is called under the lock and not while the device is hung.
    /// </summary>
    protected abstract void Receive(ReadOnlySpan<byte> data);

    /// <summary>
    /// Called under the lock before a read looks for answers.
    /// </summary>
    protected virtual void OnReading() { }

    /// <summary>
    /// Called under the lock after a read took all answers.
    /// </summary>
    protected virtual void OnAnswersTaken() { }

    /// <summary>
    /// Sends the specified data to the host.
    /// </summary>
    protected void Answer(ReadOnlySpan<byte> data)
    {
        foreach (byte value in data)
            _output.Enqueue(value);

        if (!data.IsEmpty)
            Monitor.PulseAll(_lock);
    }

    /// <summary>
    /// Runs the specified function under the lock, for reading the state of the device.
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
        }
    }

    private int Read(Connection connection, Span<byte> buffer)
    {
        long start = Stopwatch.GetTimestamp();
        lock (_lock)
        {
            while (true)
            {
                Check(connection);

                if (!IsHung)
                {
                    OnReading();
                    if (_output.Count > 0) break;
                }

                TimeSpan remaining = connection.ReadTimeout - Stopwatch.GetElapsedTime(start);
                if (remaining <= TimeSpan.Zero) throw new TimeoutException("The device did not answer.");

                Monitor.Wait(_lock, remaining);
            }

            int count = 0;
            while ((count < buffer.Length) && _output.TryDequeue(out byte value))
                buffer[count++] = value;

            if (_output.Count == 0)
                OnAnswersTaken();

            return count;
        }
    }

    private void Write(Connection connection, ReadOnlySpan<byte> data)
    {
        lock (_lock)
        {
            Check(connection);
            if (!IsHung)
                Receive(data);
        }
    }

    /// <summary>
    /// Unplugs the device, a provider that is still running cannot reach it anymore.
    /// </summary>
    public virtual void Dispose() => IsPluggedIn = false;

    #endregion

    private sealed class Connection(TestSerialDevice device, TimeSpan readTimeout) : ISerialConnection
    {
        public bool IsDisposed { get; private set; }

        public TimeSpan ReadTimeout { get; set; } = readTimeout;

        public TimeSpan WriteTimeout { get; set; }

        public void DiscardInBuffer() => device.DiscardInBuffer(this);

        public int Read(Span<byte> buffer) => device.Read(this, buffer);

        public void Write(ReadOnlySpan<byte> data) => device.Write(this, data);

        public void Dispose() => IsDisposed = true;
    }
}

/// <summary>
/// An Arduino running the 'RGB.NET_Arduino' sketch, its firmware is the protocol core of the sketch.
/// It restarts when the port is opened, with all LEDs black.
/// </summary>
internal sealed class TestArduino : TestSerialDevice
{
    #region Properties & Fields

    private readonly FakeFirmware _firmware = new();
    private int _seenShows;
    private int _ignoredWrites;
    private bool _isShowing;

    /// <summary>
    /// Gets or sets the number of LEDs of every channel, as configured in the sketch. It is used when the Arduino restarts.
    /// </summary>
    public int[] LedCounts { get; set; }

    /// <summary>
    /// Gets or sets the number of writes after the port was opened the Arduino misses, because it is still booting.
    /// </summary>
    public int WritesMissedWhileBooting { get; set; }

    /// <summary>
    /// Gets or sets what the Arduino sends for every write it misses while booting, nothing if it is empty.
    /// </summary>
    public string BootMessage { get; set; } = string.Empty;

    private volatile bool _breaksNextSet;
    /// <summary>
    /// Gets or sets a value indicating whether a color of the next SET arrives broken, so its CRC does not fit.
    /// </summary>
    public bool BreaksNextSet
    {
        get => _breaksNextSet;
        set => _breaksNextSet = value;
    }

    private volatile bool _losesByteOfNextSet;
    /// <summary>
    /// Gets or sets a value indicating whether a color of the next SET is lost on its way, so the first byte after it is taken as its CRC.
    /// </summary>
    public bool LosesByteOfNextSet
    {
        get => _losesByteOfNextSet;
        set => _losesByteOfNextSet = value;
    }

    private readonly List<byte[][]> _shows = [];
    /// <summary>
    /// Gets the colors of all channels every time they were shown.
    /// </summary>
    public byte[][][] Shows => Read(() => _shows.ToArray());

    private int _writesWhileShowing;
    /// <summary>
    /// Gets the number of writes that arrived while the Arduino showed, before the host read the answer of SHOW.
    /// The sketch cannot receive then.
    /// </summary>
    public int WritesWhileShowing => Read(() => _writesWhileShowing);

    #endregion

    #region Constructors

    public TestArduino(params int[] ledCounts)
    {
        this.LedCounts = ledCounts;
    }

    #endregion

    #region Methods

    protected override void OnOpened()
    {
        _firmware.Boot(LedCounts, [.. Enumerable.Range(0, LedCounts.Length).Select(x => 6 + x)]);
        _seenShows = 0;
        _ignoredWrites = WritesMissedWhileBooting;
        _isShowing = false;
    }

    protected override void Receive(ReadOnlySpan<byte> data)
    {
        if (_isShowing)
            _writesWhileShowing++;

        if (_ignoredWrites > 0)
        {
            _ignoredWrites--;
            Answer(Encoding.ASCII.GetBytes(BootMessage));
            return;
        }

        if (_breaksNextSet && (data.Length > 10) && (data[3] == 0x02))
        {
            _breaksNextSet = false;
            byte[] broken = data.ToArray();
            broken[^2] ^= 0xFF;
            _firmware.Feed(broken);
        }
        else if (_losesByteOfNextSet && (data.Length > 10) && (data[3] == 0x02))
        {
            _losesByteOfNextSet = false;
            _firmware.Feed([.. data[..^2], data[^1]]);
        }
        else
            _firmware.Feed(data);

        int showCount = _firmware.ShowCount;
        for (; _seenShows < showCount; _seenShows++)
        {
            byte[] colors = _firmware.GetShow(_seenShows);

            byte[][] channels = new byte[LedCounts.Length][];
            int offset = 0;
            for (int i = 0; i < channels.Length; i++)
            {
                channels[i] = colors[offset..(offset + (LedCounts[i] * 3))];
                offset += LedCounts[i] * 3;
            }

            _shows.Add(channels);
            _isShowing = true;
        }

        Answer(_firmware.TakeAnswers());
    }

    // The host read the answer of SHOW, the Arduino is done
    protected override void OnAnswersTaken() => _isShowing = false;

    public override void Dispose()
    {
        base.Dispose();
        _firmware.Dispose();
    }

    #endregion
}

/// <summary>
/// An Arduino running the sketch of v1. It answers the version command, and everything else it knows, with its prompt.
/// </summary>
internal sealed class TestV1Arduino : TestSerialDevice
{
    #region Constants

    private const byte VERSION_COMMAND = 0x0F;
    private const byte PROMPT = (byte)'>';

    #endregion

    #region Methods

    // The sketch prompts when it booted
    protected override void OnOpened() => Answer([PROMPT]);

    protected override void Receive(ReadOnlySpan<byte> data)
    {
        foreach (byte value in data)
            if (value == VERSION_COMMAND)
                Answer([PROMPT]);
    }

    #endregion
}

/// <summary>
/// A device that keeps sending something else, like a GPS receiver on a serial port.
/// </summary>
internal sealed class TestChattyDevice : TestSerialDevice
{
    #region Constants

    // A SYNC in it now and then
    private static readonly byte[] SENTENCE = [.. Encoding.ASCII.GetBytes("$GPGGA,123519,4807.038,N,01131.000,E*47\r\n"), 0xA5, 0x02];

    #endregion

    #region Methods

    protected override void Receive(ReadOnlySpan<byte> data) { }

    protected override void OnReading() => Answer(SENTENCE);

    #endregion
}
