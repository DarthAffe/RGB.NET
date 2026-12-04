using System;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Threading;

namespace RGB.NET.Devices.PhilipsHue;

/// <summary>
/// Represents the streaming to an entertainment configuration: where the bridge is, its keys and the DTLS session.
/// </summary>
/// <remarks>
/// It outlives the device. A bridge whose address changed is asked at the new one, a device that returns gets its streaming started again.
/// The start and the end of the streaming are run one after the other through <see cref="Gate"/>.
/// </remarks>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The semaphore is never waited on through its wait handle and the session is ended by the provider.")]
internal sealed class PhilipsHueTarget
{
    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly Action<PhilipsHueTarget> _onStartRequested;
    private readonly Action<PhilipsHueTarget, Exception> _onStreamFailed;

    private PhilipsHueStream? _stream;
    private Action? _resend;
    private int _startCount;

    /// <summary>
    /// Gets the configured address of the bridge.
    /// </summary>
    internal string Address { get; }

    /// <summary>
    /// Gets the application key.
    /// </summary>
    internal string ApplicationKey { get; }

    /// <summary>
    /// Gets the decoded client key.
    /// </summary>
    internal byte[] ClientKey { get; }

    /// <summary>
    /// Gets the id of the entertainment configuration.
    /// </summary>
    internal string ConfigurationId { get; }

    /// <summary>
    /// Gets the base address of the API of the bridge.
    /// </summary>
    internal Uri BaseAddress
    {
        get => Volatile.Read(ref field);
        private set => Volatile.Write(ref field, value);
    }

    /// <summary>
    /// Gets the IPv4 address of the bridge.
    /// </summary>
    internal IPAddress IPAddress
    {
        get => Volatile.Read(ref field);
        private set => Volatile.Write(ref field, value);
    }

    /// <summary>
    /// Gets the gate the start and the end of the streaming pass one after the other.
    /// </summary>
    internal SemaphoreSlim Gate { get; } = new(1, 1);

    /// <summary>
    /// Gets or sets a value indicating whether the streaming was started on the bridge and not stopped since.
    /// </summary>
    /// <remarks>
    /// Only used while <see cref="Gate"/> is held.
    /// </remarks>
    internal bool IsStarted { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the streaming has to be started.
    /// </summary>
    internal bool IsStartRequested
    {
        get => Volatile.Read(ref field);
        set => Volatile.Write(ref field, value);
    } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the bridge answered the last poll.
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
    /// Gets a value indicating whether the DTLS session is open.
    /// </summary>
    internal bool HasStream => Volatile.Read(ref _stream) != null;

    /// <summary>
    /// Gets the number of sessions opened so far, a poll that started before a session was opened does not know about it.
    /// </summary>
    internal int StartCount => Volatile.Read(ref _startCount);

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="PhilipsHueTarget"/> class.
    /// </summary>
    /// <param name="address">The configured address of the bridge.</param>
    /// <param name="applicationKey">The application key.</param>
    /// <param name="clientKey">The decoded client key.</param>
    /// <param name="configurationId">The id of the entertainment configuration.</param>
    /// <param name="baseAddress">The base address of the API of the bridge.</param>
    /// <param name="ipAddress">The IPv4 address of the bridge.</param>
    /// <param name="onStartRequested">Called when the streaming has to be started again.</param>
    /// <param name="onStreamFailed">Called when sending through the session failed, the session is closed then.</param>
    internal PhilipsHueTarget(string address, string applicationKey, byte[] clientKey, string configurationId, Uri baseAddress, IPAddress ipAddress,
                              Action<PhilipsHueTarget> onStartRequested, Action<PhilipsHueTarget, Exception> onStreamFailed)
    {
        this.Address = address;
        this.ApplicationKey = applicationKey;
        this.ClientKey = clientKey;
        this.ConfigurationId = configurationId;
        this.BaseAddress = baseAddress;
        this.IPAddress = ipAddress;
        this._onStartRequested = onStartRequested;
        this._onStreamFailed = onStreamFailed;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Sets the addresses of the bridge.
    /// </summary>
    /// <param name="baseAddress">The base address of the API of the bridge.</param>
    /// <param name="ipAddress">The IPv4 address of the bridge.</param>
    /// <returns><c>true</c> if an address changed; otherwise, <c>false</c>.</returns>
    internal bool Update(Uri baseAddress, IPAddress ipAddress)
    {
        if ((baseAddress == BaseAddress) && ipAddress.Equals(IPAddress)) return false;

        BaseAddress = baseAddress;
        IPAddress = ipAddress;
        return true;
    }

    /// <summary>
    /// Requests the streaming to be started again, for example because the device was gone.
    /// </summary>
    internal void RequestStart()
    {
        IsStartRequested = true;
        _onStartRequested(this);
    }

    /// <summary>
    /// Sets the session the colors are sent through and lets the device send all colors again.
    /// </summary>
    /// <param name="stream">The session.</param>
    internal void StartStream(PhilipsHueStream stream)
    {
        Interlocked.Exchange(ref _stream, stream)?.Dispose();
        Interlocked.Increment(ref _startCount);

        Action? resend;
        lock (_lock)
            resend = _resend;

        // The colors sent while there was no session were dropped
        resend?.Invoke();
    }

    /// <summary>
    /// Closes the session.
    /// </summary>
    /// <returns><c>true</c> if a session was open; otherwise, <c>false</c>.</returns>
    internal bool StopStream()
    {
        PhilipsHueStream? stream = Interlocked.Exchange(ref _stream, null);
        stream?.Dispose();
        return stream != null;
    }

    /// <summary>
    /// Sends the specified frame through the session. Without a session nothing is sent.
    /// </summary>
    /// <param name="frame">The frame.</param>
    internal void Send(PhilipsHueFrame frame)
    {
        PhilipsHueStream? stream = Volatile.Read(ref _stream);
        if (stream == null) return;

        try
        {
            frame.Send(stream);
        }
        catch (Exception ex)
        {
            // A session closed meanwhile was replaced or stopped on purpose
            if (Interlocked.CompareExchange(ref _stream, null, stream) != stream) return;

            stream.Dispose();
            _onStreamFailed(this, ex);
        }
    }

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
}
