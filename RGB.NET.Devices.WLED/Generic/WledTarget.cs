using System.Net;
using System.Net.Sockets;

namespace RGB.NET.Devices.WLED;

/// <summary>
/// Represents the endpoint a WLED-device receives DDP on.
/// </summary>
/// <remarks>
/// It outlives the device. A device whose address changed is sent to the new one.
/// </remarks>
internal sealed class WledTarget
{
    #region Properties & Fields

    private volatile Endpoint _current;

    /// <summary>
    /// Gets the current endpoint.
    /// </summary>
    internal IPEndPoint EndPoint => _current.EndPoint;

    /// <summary>
    /// Gets the current endpoint serialized for sending.
    /// </summary>
    internal SocketAddress Address => _current.Address;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="WledTarget"/> class.
    /// </summary>
    /// <param name="endPoint">The endpoint of the device.</param>
    internal WledTarget(IPEndPoint endPoint)
    {
        _current = new Endpoint(endPoint, endPoint.Serialize());
    }

    #endregion

    #region Methods

    /// <summary>
    /// Sets the endpoint of the device.
    /// </summary>
    /// <param name="endPoint">The endpoint of the device.</param>
    internal void Update(IPEndPoint endPoint)
    {
        if (!endPoint.Equals(_current.EndPoint))
            _current = new Endpoint(endPoint, endPoint.Serialize());
    }

    #endregion

    private sealed record Endpoint(IPEndPoint EndPoint, SocketAddress Address);
}
