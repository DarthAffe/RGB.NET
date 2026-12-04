using System.Net;
using System.Net.Sockets;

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

    #endregion

    /// <summary>
    /// Represents an endpoint of the receiver.
    /// </summary>
    /// <param name="EndPoint">The endpoint.</param>
    /// <param name="Address">The endpoint serialized for sending.</param>
    internal sealed record Endpoint(IPEndPoint EndPoint, SocketAddress Address);
}
