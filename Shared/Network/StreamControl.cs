using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using RGB.NET.Core;

namespace RGB.NET.Devices.Network;

/// <summary>
/// Represents the streams of a device-provider: starts them while the provider is connected and holds the control, ends them otherwise.
/// </summary>
/// <typeparam name="TTarget">The type of the targets the streams go to.</typeparam>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The client and the session are disposed in DisconnectAsync.")]
internal sealed class StreamControl<TTarget>
    where TTarget : StreamTarget
{
    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly RGBDeviceProviderOptions _options;

    // They outlive the devices, so a device that is gone can still be restored
    private readonly Dictionary<DeviceId, TTarget> _targets = [];

    private volatile HttpClient? _client;
    private CancellationTokenSource? _session;
    private volatile bool _isControlHeld = true;

    /// <summary>
    /// Gets the client sending the requests to the APIs of the devices.
    /// </summary>
    /// <exception cref="InvalidOperationException">The provider is not connected.</exception>
    internal HttpClient Client => _client ?? throw new InvalidOperationException("The provider is not connected.");

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="StreamControl{TTarget}"/> class.
    /// </summary>
    /// <param name="options">The options of the provider, they set how a failed start is tried again.</param>
    internal StreamControl(RGBDeviceProviderOptions options)
    {
        this._options = options;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Begins a session, streams can be started from then on.
    /// </summary>
    /// <param name="client">The client sending the requests of the session. It is disposed with the session.</param>
    internal void Connect(HttpClient client)
    {
        CancellationTokenSource? previous;
        lock (_lock)
        {
            previous = _session;
            _session = new CancellationTokenSource();
        }

        previous?.Cancel();
        previous?.Dispose();

        // A stop ends a release, the base hands the control back with the next start
        _isControlHeld = true;

        Interlocked.Exchange(ref _client, client)?.Dispose();
    }

    /// <summary>
    /// Ends all streams and the session.
    /// </summary>
    /// <returns>A task that completes when the devices are restored.</returns>
    internal async Task DisconnectAsync()
    {
        _isControlHeld = false;

        CancellationTokenSource? session;
        lock (_lock)
        {
            session = _session;
            _session = null;
        }

        // Starts that are still running end first
        if (session != null)
            await session.CancelAsync().ConfigureAwait(false);

        await StopAllAsync().ConfigureAwait(false);

        Interlocked.Exchange(ref _client, null)?.Dispose();
        session?.Dispose();
    }

    /// <summary>
    /// Ends all streams until <see cref="ResumeAsync"/> is called.
    /// </summary>
    /// <returns>A task that completes when the devices are restored.</returns>
    internal Task ReleaseAsync()
    {
        _isControlHeld = false;
        return StopAllAsync();
    }

    /// <summary>
    /// Starts the streams of all devices again. A stream that cannot be started is tried again, it does not fail the resume.
    /// </summary>
    /// <returns>A task that completes when all starts succeeded or failed.</returns>
    internal async Task ResumeAsync()
    {
        _isControlHeld = true;

        CancellationToken cancellationToken;
        TTarget[] targets;
        lock (_lock)
        {
            if (_session == null) return;

            cancellationToken = _session.Token;
            targets = [.. _targets.Values.Where(x => x.HasDevice)];
        }

        foreach (TTarget target in targets)
            target.IsStartRequested = true;

        await Task.WhenAll(targets.Select(x => StartAsync(x, cancellationToken))).ConfigureAwait(false);
    }

    /// <summary>
    /// Gets the target of the device with the specified id, it is created for a new device.
    /// </summary>
    /// <param name="id">The id of the device.</param>
    /// <param name="create">Creates the target with the specified group of the update-loop, every device has its own.</param>
    /// <returns>The target.</returns>
    internal TTarget GetOrAdd(DeviceId id, Func<int, TTarget> create)
    {
        lock (_lock)
        {
            if (!_targets.TryGetValue(id, out TTarget? target))
            {
                target = create(_targets.Count);
                _targets.Add(id, target);
            }

            return target;
        }
    }

    /// <summary>
    /// Gets the targets of all devices found so far.
    /// </summary>
    /// <returns>The targets with the ids of their devices.</returns>
    internal KeyValuePair<DeviceId, TTarget>[] GetTargets()
    {
        lock (_lock)
            return [.. _targets];
    }

    /// <summary>
    /// Starts the stream of the specified target in the background, if the provider holds the control.
    /// </summary>
    /// <param name="target">The target.</param>
    internal void Start(StreamTarget target)
    {
        if (!_isControlHeld) return;

        CancellationToken cancellationToken;
        lock (_lock)
        {
            if (_session == null) return;
            cancellationToken = _session.Token;
        }

        // Called from the poll and the update-loops, which do not wait for the requests
        _ = Task.Run(() => StartAsync(target, cancellationToken), CancellationToken.None);
    }

    private async Task StartAsync(StreamTarget target, CancellationToken cancellationToken)
    {
        try
        {
            await target.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        try
        {
            // Started by an earlier request, or the control was released since
            if (!target.IsStartRequested || !_isControlHeld) return;

            HttpClient? client = _client;
            if (client == null) return;

            // Cleared first, so a device that is gone meanwhile is started again
            target.IsStartRequested = false;

            if (await target.StartAsync(client, cancellationToken).ConfigureAwait(false))
            {
                target.IsStartFailureReported = false;
                target.FailedStarts = 0;
            }
            else
                OnStartFailed(target, null, cancellationToken);
        }
        catch (Exception ex)
        {
            OnStartFailed(target, ex, cancellationToken);
        }
        finally
        {
            target.Gate.Release();
        }
    }

    private void OnStartFailed(StreamTarget target, Exception? exception, CancellationToken cancellationToken)
    {
        target.IsStartRequested = true;
        if (cancellationToken.IsCancellationRequested) return;

        if ((exception != null) && !target.IsStartFailureReported)
        {
            target.IsStartFailureReported = true;
            target.LogStartFailed(exception);
        }

        int failedStarts = ++target.FailedStarts;

        // While the devices are watched every poll tries it again
        if (!_options.Watch.Enabled && _options.Watch.ReconnectRetry.Enabled)
            _ = RetryAsync(target, failedStarts, cancellationToken);
    }

    private async Task RetryAsync(StreamTarget target, int failedStarts, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(_options.Watch.ReconnectRetry.GetDelay(failedStarts - 1), _options.TimeProvider, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        // A start that failed since has its own retry
        if (target.FailedStarts == failedStarts)
            Start(target);
    }

    private async Task StopAllAsync()
    {
        HttpClient? client = _client;
        if (client == null) return;

        await Task.WhenAll(GetTargets().Select(x => StopAsync(x.Value, client))).ConfigureAwait(false);
    }

    private static async Task StopAsync(StreamTarget target, HttpClient client)
    {
        // Not cancelled, a release that stops halfway would leave the device in neither state
        await target.Gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            target.CloseStream();
            target.IsStartRequested = true;

            // The stream of a device that is gone ended by itself
            if (target.IsReachable)
                await target.RestoreAsync(client).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            target.LogRestoreFailed(ex);
        }
        finally
        {
            target.Gate.Release();
        }
    }

    #endregion
}