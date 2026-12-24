using System;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace RGB.NET.Devices.Network;

/// <summary>
/// Represents the stream to a network-device that has to be started through the API of the device before it shows the colors.
/// </summary>
/// <remarks>
/// It outlives the device. A device whose address changed is asked at the new one, a device that returns gets its stream started again.
/// The start and the end of the stream are run one after the other by the <see cref="StreamControl{TTarget}"/>.
/// </remarks>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The semaphore is never waited on through its wait handle, so it holds nothing to release.")]
internal abstract class StreamTarget
{
    #region Constants

    // Like the watcher, which disconnects a device after two missed polls
    private const int MISSES_UNTIL_UNREACHABLE = 2;

    #endregion

    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly Action<StreamTarget> _onStartRequested;

    private Action? _resend;
    private int _startCount;
    private int _missedPolls;

    /// <summary>
    /// Gets the configured address of the device.
    /// </summary>
    internal string Address { get; }

    /// <summary>
    /// Gets the group of the update-loop writing the device.
    /// </summary>
    internal int LoopGroup { get; }

    /// <summary>
    /// Gets the address of the API of the device.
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
    /// Gets the gate the start and the end of the stream pass one after the other.
    /// </summary>
    internal SemaphoreSlim Gate { get; } = new(1, 1);

    /// <summary>
    /// Gets or sets a value indicating whether the stream has to be started.
    /// </summary>
    internal bool IsStartRequested
    {
        get => Volatile.Read(ref field);
        set => Volatile.Write(ref field, value);
    } = true;

    /// <summary>
    /// Gets or sets a value indicating whether a failed start was logged since the last one that succeeded.
    /// </summary>
    /// <remarks>
    /// Only used while <see cref="Gate"/> is held.
    /// </remarks>
    internal bool IsStartFailureReported { get; set; }

    /// <summary>
    /// Gets or sets the number of starts that failed since the last one that succeeded.
    /// </summary>
    internal int FailedStarts
    {
        get => Volatile.Read(ref field);
        set => Volatile.Write(ref field, value);
    }

    /// <summary>
    /// Gets the number of streams started so far, a poll that began before a stream was started does not know about it.
    /// </summary>
    internal int StartCount => Volatile.Read(ref _startCount);

    /// <summary>
    /// Gets a value indicating whether the device is reachable, a single missed poll does not count.
    /// </summary>
    internal bool IsReachable => Volatile.Read(ref _missedPolls) < MISSES_UNTIL_UNREACHABLE;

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

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="StreamTarget"/> class.
    /// </summary>
    /// <param name="address">The configured address of the device.</param>
    /// <param name="loopGroup">The group of the update-loop writing the device.</param>
    /// <param name="apiAddress">The address of the API of the device.</param>
    /// <param name="ipAddress">The IPv4 address of the device.</param>
    /// <param name="onStartRequested">Called when the stream has to be started again.</param>
    protected StreamTarget(string address, int loopGroup, Uri apiAddress, IPAddress ipAddress, Action<StreamTarget> onStartRequested)
    {
        this.Address = address;
        this.LoopGroup = loopGroup;
        this.ApiAddress = apiAddress;
        this.IPAddress = ipAddress;
        this._onStartRequested = onStartRequested;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Sets the addresses of the device.
    /// </summary>
    /// <param name="apiAddress">The address of the API of the device.</param>
    /// <param name="ipAddress">The IPv4 address of the device.</param>
    /// <returns><c>true</c> if an address changed; otherwise, <c>false</c>.</returns>
    internal bool Update(Uri apiAddress, IPAddress ipAddress)
    {
        lock (_lock)
        {
            if ((apiAddress == ApiAddress) && ipAddress.Equals(IPAddress)) return false;

            ApiAddress = apiAddress;
            IPAddress = ipAddress;
            return true;
        }
    }

    /// <summary>
    /// Sets whether the device answered the last poll.
    /// </summary>
    /// <param name="isPresent"><c>true</c> if the device answered; otherwise, <c>false</c>.</param>
    internal void SetPresent(bool isPresent) => Volatile.Write(ref _missedPolls, isPresent ? 0 : Math.Min(_missedPolls + 1, MISSES_UNTIL_UNREACHABLE));

    /// <summary>
    /// Requests the stream to be started again, for example because the device was gone.
    /// </summary>
    internal void RequestStart()
    {
        IsStartRequested = true;
        _onStartRequested(this);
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

    /// <summary>
    /// Counts a stream that was started, called before it is used.
    /// </summary>
    protected void CountStart() => Interlocked.Increment(ref _startCount);

    /// <summary>
    /// Lets the queue send all colors again, the ones sent while the stream was not started were dropped.
    /// </summary>
    protected void Resend()
    {
        Action? resend;
        lock (_lock)
            resend = _resend;

        resend?.Invoke();
    }

    /// <summary>
    /// Starts the stream. <see cref="Gate"/> is held while it runs.
    /// </summary>
    /// <param name="client">The client sending the requests to the API.</param>
    /// <param name="cancellationToken">The token to cancel the start.</param>
    /// <returns><c>true</c> if the stream is started; <c>false</c> if it cannot be started yet and has to be tried again.</returns>
    internal abstract Task<bool> StartAsync(HttpClient client, CancellationToken cancellationToken);

    /// <summary>
    /// Lets the device show again what it showed before, called after <see cref="CloseStream"/> if the device is reachable. <see cref="Gate"/> is held while it runs.
    /// </summary>
    /// <param name="client">The client sending the requests to the API.</param>
    /// <returns>A task that completes when the device answered.</returns>
    internal abstract Task RestoreAsync(HttpClient client);

    /// <summary>
    /// Stops sending colors, without telling the API.
    /// </summary>
    /// <returns><c>true</c> if colors were sent before; otherwise, <c>false</c>.</returns>
    internal abstract bool CloseStream();

    /// <summary>
    /// Logs that the stream could not be started.
    /// </summary>
    /// <param name="exception">The reason.</param>
    internal abstract void LogStartFailed(Exception exception);

    /// <summary>
    /// Logs that the device does not show again what it showed before.
    /// </summary>
    /// <param name="exception">The reason.</param>
    internal abstract void LogRestoreFailed(Exception exception);

    #endregion
}