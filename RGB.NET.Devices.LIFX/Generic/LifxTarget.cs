using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace RGB.NET.Devices.LIFX;

/// <summary>
/// Represents the endpoint a LIFX-device receives messages on.
/// </summary>
/// <remarks>
/// It outlives the device. A device whose address changed is sent to the new one.
/// </remarks>
internal sealed class LifxTarget
{
    #region Properties & Fields

    private volatile Endpoint _current;
    private int _isPreparationRequested;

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
    /// Initializes a new instance of the <see cref="LifxTarget"/> class.
    /// </summary>
    /// <param name="endPoint">The endpoint of the device.</param>
    internal LifxTarget(IPEndPoint endPoint)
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

    /// <summary>
    /// Requests that the device is switched on and its firmware effect is stopped with the next write.
    /// </summary>
    internal void RequestPreparation() => Volatile.Write(ref _isPreparationRequested, 1);

    /// <summary>
    /// Takes the request of <see cref="RequestPreparation"/>.
    /// </summary>
    /// <returns><c>true</c> if the device needs to be prepared; otherwise, <c>false</c>.</returns>
    internal bool TakePreparation() => Interlocked.Exchange(ref _isPreparationRequested, 0) != 0;

    #endregion

    private sealed record Endpoint(IPEndPoint EndPoint, SocketAddress Address);
}
