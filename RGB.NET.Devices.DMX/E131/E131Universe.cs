using System;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace RGB.NET.Devices.DMX.E131;

/// <summary>
/// Represents a universe of an E1.31-receiver.
/// </summary>
/// <remarks>
/// The devices of a universe write their channels into its packet, which is sent once per update pass.
/// It outlives the devices. A rebound device writes into the current packet.
/// </remarks>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The socket is closed in Disconnect, which the provider calls when its session ends.")]
internal sealed class E131Universe
{
    #region Constants

    // The standard asks for three, so a lost one does not leave the receivers waiting for the timeout
    private const int TERMINATION_PACKETS = 3;

    #endregion

    #region Properties & Fields

    private readonly Lock _lock = new();

    private Socket? _socket;
    private IPEndPoint? _endPoint;
    private SocketAddress? _address;

    private readonly byte[] _packet;
    private byte _sequenceNumber;
    private bool _hasSent;
    private bool _isTerminated;

    /// <summary>
    /// Gets the index of the universe.
    /// </summary>
    /// <remarks>
    /// It is also the group of its update-loop.
    /// </remarks>
    internal int Index { get; }

    /// <summary>
    /// Gets the host name or IP address of the receiver.
    /// </summary>
    internal string Hostname { get; }

    /// <summary>
    /// Gets the port of the receiver.
    /// </summary>
    internal int Port { get; }

    /// <summary>
    /// Gets the channels of the packet.
    /// </summary>
    /// <remarks>
    /// Only the queues of the universe write them, on the update-loop of the universe. The devices do not share channels.
    /// </remarks>
    internal Span<byte> Channels => _packet.AsSpan(E131Packet.CHANNELS_OFFSET, E131Packet.CHANNEL_COUNT);

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="E131Universe"/> class.
    /// </summary>
    /// <param name="index">The index of the universe, it is also the group of its update-loop.</param>
    /// <param name="hostname">The host name or IP address of the receiver.</param>
    /// <param name="port">The port of the receiver.</param>
    /// <param name="packet">The packet of the universe, see <see cref="E131Packet.Create"/>.</param>
    internal E131Universe(int index, string hostname, int port, byte[] packet)
    {
        this.Index = index;
        this.Hostname = hostname;
        this.Port = port;
        this._packet = packet;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Sets the endpoint of the receiver.
    /// </summary>
    /// <param name="endPoint">The endpoint.</param>
    internal void SetEndPoint(IPEndPoint endPoint)
    {
        lock (_lock)
        {
            if (endPoint.Equals(_endPoint)) return;

            if (_socket?.AddressFamily != endPoint.AddressFamily)
            {
                _socket?.Dispose();
                _socket = new Socket(endPoint.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
            }

            _endPoint = endPoint;
            _address = endPoint.Serialize();
        }
    }

    /// <summary>
    /// Sends the packet.
    /// </summary>
    /// <remarks>
    /// Nothing is sent before the receiver has an endpoint or after the universe was terminated.
    /// </remarks>
    internal void Send()
    {
        lock (_lock)
        {
            if (_isTerminated) return;

            SendPacket();
        }
    }

    /// <summary>
    /// Tells the receivers that the universe is not sent anymore and stops sending it until <see cref="Resume"/>.
    /// </summary>
    internal void Terminate()
    {
        lock (_lock)
        {
            if (_isTerminated) return;
            _isTerminated = true;

            if (!_hasSent) return;

            _packet[E131Packet.OPTIONS_OFFSET] |= E131Packet.OPTION_STREAM_TERMINATED;
            try
            {
                for (int i = 0; i < TERMINATION_PACKETS; i++)
                    SendPacket();
            }
            catch (SocketException) { /* the receivers count the source as lost after their timeout anyway */ }
            finally
            {
                _packet[E131Packet.OPTIONS_OFFSET] &= unchecked((byte)~E131Packet.OPTION_STREAM_TERMINATED);
            }
        }
    }

    /// <summary>
    /// Sends the universe again after it was terminated.
    /// </summary>
    internal void Resume()
    {
        lock (_lock)
            _isTerminated = false;
    }

    /// <summary>
    /// Terminates the universe and closes the socket.
    /// </summary>
    /// <remarks>
    /// It is sent again once it got a new endpoint.
    /// </remarks>
    internal void Disconnect()
    {
        lock (_lock)
        {
            Terminate();

            _socket?.Dispose();
            _socket = null;
            _endPoint = null;
            _address = null;
            _hasSent = false;
            _isTerminated = false;
        }
    }

    private void SendPacket()
    {
        if ((_socket == null) || (_address == null)) return;

        _packet[E131Packet.SEQUENCE_NUMBER_OFFSET] = unchecked(_sequenceNumber++);
        _socket.SendTo(_packet, SocketFlags.None, _address);
        _hasSent = true;
    }

    #endregion
}
