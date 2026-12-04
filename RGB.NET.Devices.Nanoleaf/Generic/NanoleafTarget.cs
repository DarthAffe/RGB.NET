using System;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace RGB.NET.Devices.Nanoleaf;

/// <summary>
/// Represents the external control of a Nanoleaf-device: where its API is, where the stream goes and what the device showed before.
/// </summary>
/// <remarks>
/// It outlives the device. A device whose address changed is asked at the new one, a device that returns gets its external control started again.
/// The start and the end of the external control are run one after the other through <see cref="Gate"/>.
/// </remarks>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The semaphore is never waited on through its wait handle, so it holds nothing to release.")]
internal sealed class NanoleafTarget
{
    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly Action<NanoleafTarget> _onStartRequested;

    private volatile Endpoint? _stream;
    private Action? _resend;

    /// <summary>
    /// Gets the configured address of the device.
    /// </summary>
    internal string Address { get; }

    /// <summary>
    /// Gets the address of the API of the device with its auth token.
    /// </summary>
    internal Uri ApiAddress
    {
        get => Volatile.Read(ref field);
        private set => Volatile.Write(ref field, value);
    }

    /// <summary>
    /// Gets the IPv4 address of the device.
    /// </summary>
    internal IPAddress IPAddress
    {
        get => Volatile.Read(ref field);
        private set => Volatile.Write(ref field, value);
    }

    /// <summary>
    /// Gets the gate the start and the end of the external control pass one after the other.
    /// </summary>
    internal SemaphoreSlim Gate { get; } = new(1, 1);

    /// <summary>
    /// Gets or sets what the device showed before the external control started, <c>null</c> if it is not known.
    /// </summary>
    /// <remarks>
    /// Only used while <see cref="Gate"/> is held.
    /// </remarks>
    internal NanoleafPreviousState? PreviousState { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the external control has to be started.
    /// </summary>
    internal bool IsStartRequested
    {
        get => Volatile.Read(ref field);
        set => Volatile.Write(ref field, value);
    } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the device answered the last poll.
    /// </summary>
    internal bool IsReachable
    {
        get => Volatile.Read(ref field);
        set => Volatile.Write(ref field, value);
    }

    /// <summary>
    /// Gets a value indicating whether a device sends to this target.
    /// </summary>
    internal bool HasDevice
    {
        get
        {
            lock (_lock)
                return _resend != null;
        }
    }

    /// <summary>
    /// Gets the endpoint the stream is sent to serialized for sending, <c>null</c> while the external control is not started.
    /// </summary>
    internal SocketAddress? StreamAddress => _stream?.Address;

    /// <summary>
    /// Gets the endpoint the stream is sent to, <c>null</c> while the external control is not started.
    /// </summary>
    internal IPEndPoint? StreamEndPoint => _stream?.EndPoint;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="NanoleafTarget"/> class.
    /// </summary>
    /// <param name="address">The configured address of the device.</param>
    /// <param name="apiAddress">The address of the API of the device with its auth token.</param>
    /// <param name="ipAddress">The IPv4 address of the device.</param>
    /// <param name="onStartRequested">Called when the external control has to be started again.</param>
    internal NanoleafTarget(string address, Uri apiAddress, IPAddress ipAddress, Action<NanoleafTarget> onStartRequested)
    {
        this.Address = address;
        this.ApiAddress = apiAddress;
        this.IPAddress = ipAddress;
        this._onStartRequested = onStartRequested;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Sets the addresses of the device.
    /// </summary>
    /// <param name="apiAddress">The address of the API of the device with its auth token.</param>
    /// <param name="ipAddress">The IPv4 address of the device.</param>
    /// <returns><c>true</c> if an address changed; otherwise, <c>false</c>.</returns>
    internal bool Update(Uri apiAddress, IPAddress ipAddress)
    {
        if ((apiAddress == ApiAddress) && ipAddress.Equals(IPAddress)) return false;

        ApiAddress = apiAddress;
        IPAddress = ipAddress;
        return true;
    }

    /// <summary>
    /// Requests the external control to be started again, for example because the device was gone.
    /// </summary>
    internal void RequestStart()
    {
        IsStartRequested = true;
        _onStartRequested(this);
    }

    /// <summary>
    /// Sets the endpoint the stream is sent to and lets the device send all colors again.
    /// </summary>
    /// <param name="endPoint">The endpoint.</param>
    internal void StartStream(IPEndPoint endPoint)
    {
        if (!endPoint.Equals(_stream?.EndPoint))
            _stream = new Endpoint(endPoint, endPoint.Serialize());

        Action? resend;
        lock (_lock)
            resend = _resend;

        // The colors sent while the external control was not started were dropped
        resend?.Invoke();
    }

    /// <summary>
    /// Stops sending the stream.
    /// </summary>
    internal void StopStream() => _stream = null;

    /// <summary>
    /// Sets the queue that sends to this target.
    /// </summary>
    /// <param name="resend">Lets the queue send all colors again.</param>
    internal void Attach(Action resend)
    {
        lock (_lock)
            _resend = resend;
    }

    /// <summary>
    /// Removes the queue that sends to this target, if no other queue was attached since.
    /// </summary>
    /// <param name="resend">The action the queue was attached with.</param>
    internal void Detach(Action resend)
    {
        lock (_lock)
            if (_resend == resend)
                _resend = null;
    }

    #endregion

    private sealed record Endpoint(IPEndPoint EndPoint, SocketAddress Address);
}
