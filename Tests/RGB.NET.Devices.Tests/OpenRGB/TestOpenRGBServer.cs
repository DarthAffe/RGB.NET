using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Devices.Tests.OpenRGB;

/// <summary>
/// An OpenRGB server on a loopback port, writing its controllers as the OpenRGB SDK documentation describes them.
/// </summary>
internal sealed class TestOpenRGBServer : IAsyncDisposable
{
    #region Constants

    public const uint REQUEST_CONTROLLER_COUNT = 0;
    public const uint REQUEST_CONTROLLER_DATA = 1;
    public const uint REQUEST_PROTOCOL_VERSION = 40;
    public const uint SET_CLIENT_NAME = 50;
    public const uint DEVICE_LIST_UPDATED = 100;
    public const uint UPDATE_LEDS = 1050;
    public const uint UPDATE_MODE = 1101;

    private static readonly TimeSpan WAIT_TIMEOUT = TimeSpan.FromSeconds(5);

    #endregion

    #region Properties & Fields

    private readonly CancellationTokenSource _cts = new();
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly Task _acceptTask;
    private readonly List<Connection> _connections = [];
    private readonly List<Task> _serveTasks = [];

    /// <summary>
    /// Gets the port the server listens on.
    /// </summary>
    public int Port { get; }

    /// <summary>
    /// The highest protocol version of the server, it does not answer the version request with 0.
    /// </summary>
    public uint ProtocolVersion { get; set; } = 4;

    /// <summary>
    /// A server that does not answer requests for controller data.
    /// </summary>
    public bool IgnoresControllerData { get; set; }

    /// <summary>
    /// A server that does not answer requests for the controller count.
    /// </summary>
    public bool IgnoresControllerCount { get; set; }

    /// <summary>
    /// The number of requests for controller data that are not answered, like the ones OpenRGB 1.1 misses after its devices changed.
    /// </summary>
    public int MissedControllerDataRequests { get; set; }

    /// <summary>
    /// Holds back the replies to requests for controller data until it completes, none if it is not set.
    /// </summary>
    public Task ControllerDataGate
    {
        get => Volatile.Read(ref field);
        set => Volatile.Write(ref field, value);
    }

    /// <summary>
    /// A server that is down closes every connection right after accepting it.
    /// </summary>
    public bool IsDown
    {
        get => Volatile.Read(ref field);
        set => Volatile.Write(ref field, value);
    }

    public List<TestController> Controllers { get; set; } = [];

    private readonly ConcurrentQueue<Packet> _packets = new();
    public IEnumerable<Packet> Packets => _packets;

    /// <summary>
    /// What the client did wrong, the server drops the connection after each.
    /// </summary>
    public ConcurrentQueue<string> Violations { get; } = new();

    private int _connectionCount;
    public int ConnectionCount => Volatile.Read(ref _connectionCount);

    /// <summary>
    /// Gets the number of connections the client did not close yet.
    /// </summary>
    public int OpenConnectionCount => GetConnections().Length;

    #endregion

    #region Constructors

    public TestOpenRGBServer()
    {
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _acceptTask = AcceptAsync();
    }

    #endregion

    #region Methods

    /// <summary>
    /// Stops the server, the port refuses connections.
    /// </summary>
    public void Stop() => _listener.Stop();

    private async Task AcceptAsync()
    {
        try
        {
            while (true)
            {
                Socket socket = await _listener.AcceptSocketAsync(_cts.Token);
                if (IsDown)
                {
                    socket.Dispose();
                    continue;
                }

                Connection connection = new(new NetworkStream(socket, true));
                lock (_connections)
                {
                    _connections.Add(connection);
                    _serveTasks.Add(ServeAsync(connection));
                }

                Interlocked.Increment(ref _connectionCount);
            }
        }
        catch { /* stopped */ }
    }

    private async Task ServeAsync(Connection connection)
    {
        // The next connection is accepted on its own
        await Task.Yield();

        Stream stream = connection.Stream;
        uint protocolVersion = 0;
        try
        {
            byte[] header = new byte[16];
            while (true)
            {
                await stream.ReadExactlyAsync(header, _cts.Token);
                if (Encoding.ASCII.GetString(header, 0, 4) != "ORGB")
                {
                    Violations.Enqueue("A packet without the magic was sent.");
                    return;
                }

                uint deviceIndex = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4));
                uint command = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(8));
                byte[] data = new byte[BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(12))];
                await stream.ReadExactlyAsync(data, _cts.Token);

                _packets.Enqueue(new Packet(deviceIndex, command, data));

                switch (command)
                {
                    case REQUEST_PROTOCOL_VERSION when ProtocolVersion > 0:
                        protocolVersion = Math.Min(ProtocolVersion, BinaryPrimitives.ReadUInt32LittleEndian(data));
                        await SendAsync(connection, 0, command, UInt32(ProtocolVersion));
                        break;

                    case REQUEST_CONTROLLER_COUNT when !IgnoresControllerCount:
                        await SendAsync(connection, 0, command, UInt32((uint)Controllers.Count));
                        break;

                    case REQUEST_CONTROLLER_DATA when !IgnoresControllerData:
                        // The client has to ask in the version both sides speak, or without one on version 0
                        uint? requested = data.Length switch
                        {
                            0 when protocolVersion == 0 => 0,
                            4 => BinaryPrimitives.ReadUInt32LittleEndian(data),
                            _ => null
                        };

                        if (requested != protocolVersion)
                        {
                            Violations.Enqueue($"The controller data was requested in version {requested?.ToString() ?? "?"} instead of {protocolVersion}.");
                            return;
                        }

                        if (MissedControllerDataRequests > 0)
                        {
                            MissedControllerDataRequests--;
                            break;
                        }

                        if (ControllerDataGate is { } gate)
                            await gate.WaitAsync(_cts.Token);

                        // OpenRGB does not answer indices it does not know
                        List<TestController> controllers = Controllers;
                        if (deviceIndex < controllers.Count)
                            await SendAsync(connection, deviceIndex, command, controllers[(int)deviceIndex].Serialize(protocolVersion));
                        break;
                }
            }
        }
        catch { /* closed */ }
        finally
        {
            lock (_connections)
                _connections.Remove(connection);

            await stream.DisposeAsync();
        }
    }

    private static async Task SendAsync(Connection connection, uint deviceIndex, uint command, byte[] data)
    {
        byte[] packet = new byte[16 + data.Length];
        Encoding.ASCII.GetBytes("ORGB", packet);
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(4), deviceIndex);
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(8), command);
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(12), (uint)data.Length);
        data.CopyTo(packet, 16);

        // The replies and the notifications of the device list do not mix
        await connection.WriteLock.WaitAsync();
        try
        {
            await connection.Stream.WriteAsync(packet);
        }
        finally
        {
            connection.WriteLock.Release();
        }
    }

    private static byte[] UInt32(uint value)
    {
        byte[] data = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(data, value);
        return data;
    }

    public async Task SendDeviceListUpdatedAsync()
    {
        foreach (Connection connection in GetConnections())
            await SendAsync(connection, 0, DEVICE_LIST_UPDATED, []);
    }

    public void DropConnections()
    {
        foreach (Connection connection in GetConnections())
            connection.Stream.Dispose();
    }

    private Connection[] GetConnections()
    {
        lock (_connections)
            return [.. _connections];
    }

    public async Task<Packet> WaitForPacketAsync(Func<Packet, bool> predicate)
    {
        DateTime end = DateTime.UtcNow + WAIT_TIMEOUT;
        while (DateTime.UtcNow < end)
        {
            Packet packet = _packets.LastOrDefault(predicate);
            if (packet != null) return packet;

            await Task.Delay(10);
        }

        throw new AssertFailedException("The server did not receive the expected packet.");
    }

    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync();
        Stop();
        await _acceptTask;
        DropConnections();

        Task[] serveTasks;
        lock (_connections)
            serveTasks = [.. _serveTasks];

        await Task.WhenAll(serveTasks);
        _cts.Dispose();
    }

    #endregion

    public sealed record Packet(uint DeviceIndex, uint Command, byte[] Data)
    {
        public byte[] GetColor(int led) => Data.AsSpan(6 + (led * 4), 4).ToArray();
    }

    private sealed record Connection(NetworkStream Stream)
    {
        public SemaphoreSlim WriteLock { get; } = new(1, 1);
    }
}

/// <summary>
/// A controller of the <see cref="TestOpenRGBServer"/>.
/// </summary>
internal sealed record TestController(int Type, string Name, string Vendor, string Serial, string Location, string[] Modes, int ActiveMode, TestZone[] Zones, string[] LedNames)
{
    public const uint FLAG_HAS_PER_LED_COLOR = 1 << 5;

    /// <summary>
    /// The current colors, 4 bytes per LED. Black if they are not set.
    /// </summary>
    public byte[] Colors { get; init; }

    public static TestController Create(int type, string name, string location, string serial, bool hasDirectMode, params TestZone[] zones)
    {
        int ledCount = zones.Sum(x => x.LedCount);
        string[] modes = hasDirectMode ? ["Static", "Direct", "Rainbow Wave"] : ["Static", "Rainbow Wave"];
        return new TestController(type, name, "Vendor", serial, location, modes, 0, zones, [.. Enumerable.Range(0, ledCount).Select(i => $"LED {i}")]);
    }

    /// <summary>
    /// The data of the mode at the specified index, as it is written in the controller data.
    /// </summary>
    public byte[] SerializeMode(int index, uint version)
    {
        using MemoryStream stream = new();
        using BinaryWriter writer = new(stream);

        WriteString(writer, Modes[index]);
        writer.Write(index + 100); // Value
        writer.Write(Modes[index] == "Direct" ? FLAG_HAS_PER_LED_COLOR : 0u);
        writer.Write(1u); // Speed min
        writer.Write(5u); // Speed max
        if (version >= 3)
        {
            writer.Write(0u); // Brightness min
            writer.Write(100u); // Brightness max
        }
        writer.Write(0u); // Colors min
        writer.Write(1u); // Colors max
        writer.Write(3u); // Speed
        if (version >= 3)
            writer.Write(100u); // Brightness
        writer.Write(0u); // Direction
        writer.Write(1u); // Color mode
        writer.Write((ushort)1);
        writer.Write(new byte[] { 255, 0, 0, 0 });

        writer.Flush();
        return stream.ToArray();
    }

    public byte[] Serialize(uint version)
    {
        using MemoryStream stream = new();
        using BinaryWriter writer = new(stream);

        writer.Write(0u); // Data size, set at the end
        writer.Write(Type);
        WriteString(writer, Name);
        if (version >= 1)
            WriteString(writer, Vendor);
        WriteString(writer, "Description");
        WriteString(writer, "1.0");
        WriteString(writer, Serial);
        WriteString(writer, Location);

        writer.Write((ushort)Modes.Length);
        writer.Write(ActiveMode);
        for (int i = 0; i < Modes.Length; i++)
            writer.Write(SerializeMode(i, version));

        writer.Write((ushort)Zones.Length);
        foreach (TestZone zone in Zones)
        {
            WriteString(writer, zone.Name);
            writer.Write(zone.Matrix == null ? 1 : 2);
            writer.Write(0u); // Leds min
            writer.Write((uint)zone.LedCount); // Leds max
            writer.Write((uint)zone.LedCount);

            if (zone.Matrix is { } matrix)
            {
                writer.Write((ushort)(8 + (matrix.Length * 4)));
                writer.Write((uint)zone.MatrixHeight);
                writer.Write((uint)(matrix.Length / zone.MatrixHeight));
                foreach (uint index in matrix)
                    writer.Write(index);
            }
            else
                writer.Write((ushort)0);

            if (version >= 4)
            {
                writer.Write((ushort)zone.Segments.Length);
                foreach (TestSegment segment in zone.Segments)
                {
                    WriteString(writer, segment.Name);
                    writer.Write(1);
                    writer.Write((uint)segment.Start);
                    writer.Write((uint)segment.LedCount);
                }
            }
        }

        writer.Write((ushort)LedNames.Length);
        foreach (string led in LedNames)
        {
            WriteString(writer, led);
            writer.Write(0u);
        }

        byte[] colors = Colors ?? new byte[LedNames.Length * 4];
        writer.Write((ushort)(colors.Length / 4));
        writer.Write(colors);

        writer.Flush();
        byte[] data = stream.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(data, (uint)data.Length);
        return data;
    }

    private static void WriteString(BinaryWriter writer, string value)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(value);
        writer.Write((ushort)(bytes.Length + 1));
        writer.Write(bytes);
        writer.Write((byte)0);
    }
}

/// <summary>
/// A zone of a <see cref="TestController"/>.
/// </summary>
internal sealed record TestZone(string Name, int LedCount, uint[] Matrix = null, int MatrixHeight = 1, params TestSegment[] Segments);

/// <summary>
/// A segment of a <see cref="TestZone"/>.
/// </summary>
internal sealed record TestSegment(string Name, int Start, int LedCount);
