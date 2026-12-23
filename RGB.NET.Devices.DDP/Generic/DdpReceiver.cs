using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace RGB.NET.Devices.DDP;

/// <summary>
/// Represents a DDP-receiver, shared by the devices on it.
/// </summary>
/// <remarks>
/// It outlives the devices. A device whose receiver got another address is sent to the new one.
/// </remarks>
internal sealed class DdpReceiver
{
    #region Properties & Fields

    private readonly Lock _sendLock = new();
    private byte _sequence;

    private volatile Endpoint? _current;

    /// <summary>
    /// Gets the host name or IP address of the receiver.
    /// </summary>
    internal string Hostname { get; }

    /// <summary>
    /// Gets the port of the receiver.
    /// </summary>
    internal int Port { get; }

    /// <summary>
    /// Gets the current endpoint of the receiver, <c>null</c> until its host name is resolved.
    /// </summary>
    internal Endpoint? Current => _current;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="DdpReceiver"/> class.
    /// </summary>
    /// <param name="hostname">The host name or IP address of the receiver.</param>
    /// <param name="port">The port of the receiver.</param>
    internal DdpReceiver(string hostname, int port)
    {
        this.Hostname = hostname;
        this.Port = port;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Sets the endpoint of the receiver.
    /// </summary>
    /// <param name="endPoint">The endpoint.</param>
    internal void SetEndPoint(IPEndPoint endPoint)
    {
        if (!endPoint.Equals(_current?.EndPoint))
            _current = new Endpoint(endPoint, endPoint.Serialize());
    }

    /// <summary>
    /// Sends the frame of a device.
    /// </summary>
    /// <remarks>
    /// The receiver counts the packets of all its devices, which are written by different threads.
    /// </remarks>
    /// <param name="frame">The frame.</param>
    /// <param name="socket">The UDP socket of the device.</param>
    /// <param name="address">The serialized endpoint of the receiver.</param>
    /// <exception cref="SocketException">A packet could not be sent.</exception>
    internal void Send(DdpFrame frame, Socket socket, SocketAddress address)
    {
        lock (_sendLock)
            frame.Send(socket, address, ref _sequence);
    }

    #endregion

    /// <summary>
    /// Represents an endpoint of the receiver.
    /// </summary>
    /// <param name="EndPoint">The endpoint.</param>
    /// <param name="Address">The endpoint serialized for sending.</param>
    internal sealed record Endpoint(IPEndPoint EndPoint, SocketAddress Address);
}
