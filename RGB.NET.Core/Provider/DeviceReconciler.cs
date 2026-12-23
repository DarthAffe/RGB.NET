using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace RGB.NET.Core.Provider;

/// <summary>
/// Holds the devices of a provider and changes them to match what its watcher and its writes report.
/// </summary>
/// <remarks>
/// Reports are queued and applied one after another on the thread pool. It creates, rebinds, disconnects and removes the devices and raises the events of these changes.
/// </remarks>
/// <typeparam name="TDescriptor">The type of the descriptors of the devices.</typeparam>
internal sealed class DeviceReconciler<TDescriptor>
    where TDescriptor : DeviceDescriptor
{
    #region Properties & Fields

    private readonly IReconciledProvider<TDescriptor> _provider;
    private readonly RGBDeviceProviderOptions _options;
    private readonly ILogger _logger;

    private Task _task = Task.CompletedTask;
    private volatile Channel<ReconcileItem>? _channel;

    // All changes to the devices happen one after another
    private readonly Lock _lock = new();
    private readonly Dictionary<DeviceId, DeviceEntry> _entries = [];

    private readonly Dictionary<DeviceId, int> _createFailures = [];

    // Devices disconnected by failed writes, by id so a replaced device keeps it
    private readonly Dictionary<DeviceId, ReconnectDelay> _reconnectDelays = [];
    private readonly HashSet<DeviceId> _reportedDuplicates = [];

    // Devices whose queue waits for a running write before it is released, with an own lock since the other one is held while a slow SDK creates a device
    private readonly Lock _disposalLock = new();
    private readonly List<Task> _pendingDisposals = [];

    private bool _isControlReleased;

    /// <summary>
    /// Gets a snapshot of the devices, including the disconnected ones.
    /// </summary>
    public ImmutableArray<IRGBDevice> Devices { get; private set; } = [];

    /// <summary>
    /// Gets a bool indicating whether the control over the devices is released.
    /// </summary>
    /// <remarks>
    /// It waits for a running change of the devices.
    /// </remarks>
    public bool IsControlReleased
    {
        get
        {
            lock (_lock)
                return _isControlReleased;
        }
    }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="DeviceReconciler{TDescriptor}"/> class.
    /// </summary>
    /// <param name="provider">The provider of the devices.</param>
    /// <param name="options">The options of the provider.</param>
    /// <param name="logger">The logger of the provider.</param>
    public DeviceReconciler(IReconciledProvider<TDescriptor> provider, RGBDeviceProviderOptions options, ILogger logger)
    {
        this._provider = provider;
        this._options = options;
        this._logger = logger;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Starts applying reports.
    /// </summary>
    /// <param name="stopToken">The token of the stop. It has to be canceled before <see cref="StopAsync"/>, so the stop does not wait for a debounce.</param>
    public void Start(CancellationToken stopToken)
    {
        Channel<ReconcileItem> channel = Channel.CreateUnbounded<ReconcileItem>(new UnboundedChannelOptions { SingleReader = true });
        _channel = channel;
        _task = Task.Run(() => RunAsync(channel, stopToken), CancellationToken.None);
    }

    /// <summary>
    /// Stops applying reports and removes all devices.
    /// </summary>
    /// <remarks>
    /// It waits for the running change of the devices, but not for their running writes, see <see cref="WaitForDisposalsAsync"/>.
    /// </remarks>
    /// <returns>A task that completes when all devices are removed.</returns>
    public async Task StopAsync()
    {
        // Nothing changes the devices after this
        _channel?.Writer.TryComplete();
        _channel = null;
        await _task.ConfigureAwait(false);

        Changes changes = new();
        lock (_lock)
        {
            foreach (DeviceEntry entry in _entries.Values.ToArray())
                RemoveEntry(entry, changes);

            PublishDevices(changes);
            _createFailures.Clear();
            ClearReconnectDelays();
            _isControlReleased = false;
        }

        Raise(changes);
    }

    /// <summary>
    /// Reports an event of the watcher.
    /// </summary>
    /// <param name="deviceEvent">The event.</param>
    /// <param name="isFirst">A value indicating whether it is the first snapshot of the session.</param>
    public void ReportWatcherEvent(DeviceEvent<TDescriptor> deviceEvent, bool isFirst) => Post(new WatcherItem(deviceEvent, isFirst));

    /// <summary>
    /// Reports that the session was lost, which disconnects all devices.
    /// </summary>
    /// <param name="reason">The exception that caused the loss, if there is one.</param>
    /// <returns>A task that completes when the devices are disconnected.</returns>
    public Task ReportSessionLostAsync(Exception? reason)
    {
        SessionLostItem item = new(reason);
        return Post(item) ? item.Handled.Task : Task.CompletedTask;
    }

    /// <summary>
    /// Reports that a device has to be disconnected because of its writes.
    /// </summary>
    /// <param name="device">The device.</param>
    /// <param name="result">The result of the last write.</param>
    public void ReportWriteFailed(RGBDevice device, UpdateResult result) => Post(new WriteFailedItem(device, result));

    /// <summary>
    /// Reports that a device was written, which ends its reconnect delay.
    /// </summary>
    /// <param name="device">The device.</param>
    public void ReportWriteSucceeded(RGBDevice device) => Post(new WriteSucceededItem(device));

    /// <summary>
    /// Suspends the connected devices or connects the suspended ones again with a full flush.
    /// </summary>
    /// <param name="isReleased">A value indicating whether the control is released.</param>
    /// <returns><c>true</c> if the control changed; <c>false</c> if it already was in that state.</returns>
    public bool SetControlReleased(bool isReleased)
    {
        Changes changes = new();
        lock (_lock)
        {
            if (_isControlReleased == isReleased) return false;
            _isControlReleased = isReleased;

            foreach (DeviceEntry entry in _entries.Values)
            {
                RGBDevice device = entry.Device;
                if (isReleased && (device.ConnectionState == DeviceConnectionState.Connected))
                    changes.AddConnectionChange(device.ChangeConnectionState(DeviceConnectionState.Suspended, ConnectionChangeReason.ControlReleased));
                else if (!isReleased && (device.ConnectionState == DeviceConnectionState.Suspended))
                {
                    device.UpdateQueue.RequestFlush();
                    changes.AddConnectionChange(device.ChangeConnectionState(DeviceConnectionState.Connected, ConnectionChangeReason.ControlResumed));
                }
            }
        }

        Raise(changes);
        return true;
    }

    /// <summary>
    /// Removes a disconnected device.
    /// </summary>
    /// <param name="device">The device.</param>
    /// <returns><c>true</c> if the device was removed; <c>false</c> if it is not one of the devices or not disconnected.</returns>
    public bool Remove(IRGBDevice device)
    {
        Changes changes = new();
        lock (_lock)
        {
            if (!_entries.TryGetValue(device.Id, out DeviceEntry? entry) || (entry.Device != device)
             || (device.ConnectionState != DeviceConnectionState.Disconnected)) return false;

            RemoveEntry(entry, changes);
            PublishDevices(changes);
        }

        Raise(changes);
        return true;
    }

    /// <summary>
    /// Waits for the removed devices that are still disposed.
    /// </summary>
    /// <returns>A task that completes once no removed device is written anymore.</returns>
    public Task WaitForDisposalsAsync()
    {
        lock (_disposalLock)
        {
            _pendingDisposals.RemoveAll(x => x.IsCompleted);
            return Task.WhenAll(_pendingDisposals);
        }
    }

    private bool Post(ReconcileItem item) => _channel?.Writer.TryWrite(item) ?? false;

    private async Task RunAsync(Channel<ReconcileItem> channel, CancellationToken stopToken)
    {
        ChannelReader<ReconcileItem> reader = channel.Reader;
        List<ReconcileItem> batch = [];
        try
        {
            while (await reader.WaitToReadAsync(stopToken).ConfigureAwait(false))
            {
                if (!reader.TryRead(out ReconcileItem? first)) continue;

                // A replug reports a burst of changes, the first snapshot of a session is applied right away
                if ((first is WatcherItem { IsFirst: false }) && (_options.Watch.Debounce > TimeSpan.Zero))
                    await Task.Delay(_options.Watch.Debounce, _options.TimeProvider, stopToken).ConfigureAwait(false);

                batch.Add(first);
                while (reader.TryRead(out ReconcileItem? item))
                    batch.Add(item);

                Reconcile(batch);
                batch.Clear();
            }
        }
        catch (OperationCanceledException) when (stopToken.IsCancellationRequested) { }
        catch (Exception ex)
        {
            _logger.ProviderFailed(ex, _provider.Name);
        }
        finally
        {
            channel.Writer.TryComplete();
            while (reader.TryRead(out ReconcileItem? item))
                Complete(item);
        }
    }

    private void Reconcile(List<ReconcileItem> batch)
    {
        try
        {
            Changes changes = new();
            bool isFirstSnapshot = false;
            lock (_lock)
            {
                foreach (ReconcileItem item in batch)
                {
                    try
                    {
                        Apply(item, changes);
                    }
                    catch (Exception ex)
                    {
                        _logger.ReconcileFailed(ex, _provider.Name);
                    }

                    if (item is WatcherItem { IsFirst: true })
                        isFirstSnapshot = true;
                }

                PublishDevices(changes);
            }

            Raise(changes);

            if (isFirstSnapshot)
                _provider.CompleteStart();
        }
        finally
        {
            foreach (ReconcileItem item in batch)
                Complete(item);
        }
    }

    private static void Complete(ReconcileItem item) => (item as SessionLostItem)?.Handled.TrySetResult();

    private void Apply(ReconcileItem item, Changes changes)
    {
        switch (item)
        {
            case WatcherItem { Event: DeviceEvent<TDescriptor>.Snapshot snapshot } snapshotItem:
                if (snapshotItem.IsFirst)
                {
                    _createFailures.Clear();
                    _reportedDuplicates.Clear();
                    ClearReconnectDelays();
                }

                HashSet<DeviceId> present = [];
                foreach (TDescriptor descriptor in snapshot.Present)
                {
                    if (!present.Add(descriptor.Id))
                    {
                        // Once per session, polling watchers report it with every poll
                        if (_reportedDuplicates.Add(descriptor.Id))
                            _logger.DuplicateDeviceId(_provider.Name, descriptor.Id);

                        continue;
                    }

                    Arrive(descriptor, changes);
                }

                foreach (DeviceEntry entry in _entries.Values.ToArray())
                    if (!present.Contains(entry.Device.Id))
                        Disconnect(entry, ConnectionChangeReason.Departed, null, changes);

                if (_createFailures.Count > 0)
                    foreach (DeviceId id in _createFailures.Keys.ToArray())
                        if (!present.Contains(id))
                            _createFailures.Remove(id);

                // A device that was gone might work again once it returns
                if (_reconnectDelays.Count > 0)
                    foreach (DeviceId id in _reconnectDelays.Keys.ToArray())
                        if (!present.Contains(id))
                            RemoveReconnectDelay(id);
                break;

            case WatcherItem { Event: DeviceEvent<TDescriptor>.Arrived arrived }:
                Arrive(arrived.Descriptor, changes);
                break;

            case WatcherItem { Event: DeviceEvent<TDescriptor>.Departed departed }:
                _createFailures.Remove(departed.Id);
                RemoveReconnectDelay(departed.Id);
                if (_entries.TryGetValue(departed.Id, out DeviceEntry? departedEntry))
                    Disconnect(departedEntry, ConnectionChangeReason.Departed, null, changes);
                break;

            case SessionLostItem sessionLost:
                foreach (DeviceEntry entry in _entries.Values)
                    Disconnect(entry, ConnectionChangeReason.SessionLost, sessionLost.Reason, changes);
                break;

            case WriteFailedItem writeFailed:
                if (!_entries.TryGetValue(writeFailed.Device.Id, out DeviceEntry? failedEntry) || (failedEntry.Device != writeFailed.Device)) break;

                if (writeFailed.Result == UpdateResult.DeviceGone)
                    Disconnect(failedEntry, ConnectionChangeReason.Departed, null, changes);
                else if (Disconnect(failedEntry, ConnectionChangeReason.WriteFailures, null, changes))
                    DelayReconnect(failedEntry.Device.Id);
                break;

            case WriteSucceededItem writeSucceeded:
                // A write that was still running at the disconnect does not count, its delay would be gone without bringing it back
                if (_entries.TryGetValue(writeSucceeded.Device.Id, out DeviceEntry? succeededEntry) && (succeededEntry.Device == writeSucceeded.Device)
                 && (succeededEntry.Device.ConnectionState == DeviceConnectionState.Connected))
                    RemoveReconnectDelay(writeSucceeded.Device.Id);
                break;

            case RemoveDueItem removeDue:
                if ((removeDue.Entry.RemoveGeneration == removeDue.Generation)
                 && (removeDue.Entry.Device.ConnectionState == DeviceConnectionState.Disconnected)
                 && _entries.ContainsKey(removeDue.Entry.Device.Id))
                    RemoveEntry(removeDue.Entry, changes);
                break;
        }
    }

    /// <summary>
    /// Keeps a device whose writes or rebind failed away for a delay that grows with every failure in a row.
    /// </summary>
    /// <remarks>
    /// A fresh snapshot brings it back after the delay. The first successful write ends the row.
    /// </remarks>
    /// <param name="id">The id of the device.</param>
    /// <returns>The delay of the device.</returns>
    private ReconnectDelay DelayReconnect(DeviceId id)
    {
        if (!_reconnectDelays.TryGetValue(id, out ReconnectDelay? delay))
            _reconnectDelays.Add(id, delay = new ReconnectDelay());

        delay.Timer?.Dispose();
        delay.Timer = null;

        RetryOptions retry = _options.Watch.ReconnectRetry;
        if (!retry.Enabled)
        {
            delay.Wait = Timeout.InfiniteTimeSpan;
            return delay;
        }

        TimeSpan wait = retry.GetDelay(delay.Failures++);
        delay.Start = _options.TimeProvider.GetTimestamp();
        delay.Wait = wait;
        delay.Timer = _options.TimeProvider.CreateTimer(_ => _provider.RequestRescan(), null, wait, Timeout.InfiniteTimeSpan);
        _logger.DeviceReconnectDelayed(_provider.Name, id, wait, delay.Failures);
        return delay;
    }

    // Monotonic like the timer, a clock change does not keep the device away
    private bool IsReconnectDelayed(DeviceId id)
        => _reconnectDelays.TryGetValue(id, out ReconnectDelay? delay)
        && ((delay.Wait == Timeout.InfiniteTimeSpan) || (_options.TimeProvider.GetElapsedTime(delay.Start) < delay.Wait));

    private void RemoveReconnectDelay(DeviceId id)
    {
        if (_reconnectDelays.Remove(id, out ReconnectDelay? delay))
            delay.Timer?.Dispose();
    }

    private void ClearReconnectDelays()
    {
        foreach (ReconnectDelay delay in _reconnectDelays.Values)
            delay.Timer?.Dispose();

        _reconnectDelays.Clear();
    }

    private void Arrive(TDescriptor descriptor, Changes changes)
    {
        // Not even a replacement, it would fail the same way
        if (IsReconnectDelayed(descriptor.Id)) return;

        if (!_entries.TryGetValue(descriptor.Id, out DeviceEntry? entry))
        {
            Add(descriptor, changes);
            return;
        }

        RGBDevice device = entry.Device;
        if (!IsSameLedSet(entry.Descriptor, descriptor) || IsOtherHardware(entry.Descriptor, descriptor))
        {
            RemoveEntry(entry, changes);
            Add(descriptor, changes);
            return;
        }

        if (device.ConnectionState != DeviceConnectionState.Disconnected) return;

        // A write from before the disconnect might still use the old transport, a fresh snapshot after it brings the device back
        Task write = device.UpdateQueue.WaitForWriteAsync();
        if (!write.IsCompleted)
        {
            _ = write.ContinueWith(_ => _provider.RequestRescan(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            return;
        }

        bool isRebound;
        try
        {
            // Another USB id is other hardware, the device-info and layout would not fit it
            isRebound = (entry.Descriptor.UsbId == descriptor.UsbId) && _provider.TryRebind(device, descriptor);
        }
        catch (Exception ex)
        {
            // The hardware might only be busy, a new device would fail the same way
            int failures = ++DelayReconnect(device.Id).RebindFailures;
            if (failures == 1)
                _logger.DeviceRebindFailed(ex, _provider.Name, device.Id);
            else
                _logger.DeviceRebindFailedAgain(ex, _provider.Name, device.Id, failures);

            return;
        }

        if (!isRebound)
        {
            RemoveEntry(entry, changes);
            Add(descriptor, changes);
            return;
        }

        entry.Descriptor = descriptor;
        CancelRemoveTimer(entry);
        device.UpdateQueue.Rebind();

        ConnectionChangeReason reason = entry.DisconnectReason == ConnectionChangeReason.SessionLost ? ConnectionChangeReason.SessionRestored : ConnectionChangeReason.Rebound;
        DeviceConnectionState state = _isControlReleased ? DeviceConnectionState.Suspended : DeviceConnectionState.Connected;
        changes.AddConnectionChange(device.ChangeConnectionState(state, reason));
        _logger.DeviceReconnected(_provider.Name, device.Id, reason);
    }

    private static bool IsSameLedSet(TDescriptor known, TDescriptor arrived)
        => (known.LedSignature == null) || (arrived.LedSignature == null) || (known.LedSignature == arrived.LedSignature);

    // Not by the model, for some providers it is a name the user can change
    private static bool IsOtherHardware(TDescriptor known, TDescriptor arrived)
        => (known.UsbId != null) && (arrived.UsbId != null) && (known.UsbId != arrived.UsbId);

    private void Add(TDescriptor descriptor, Changes changes)
    {
        RGBDevice? device = TryCreateDevice(descriptor);
        if (device == null) return;

        // Not published yet, so it starts suspended without an event
        if (_isControlReleased)
            device.ChangeConnectionState(DeviceConnectionState.Suspended, ConnectionChangeReason.ControlReleased);

        _entries.Add(device.Id, new DeviceEntry(device, descriptor));
        changes.Added.Add(device);
    }

    private bool Disconnect(DeviceEntry entry, ConnectionChangeReason reason, Exception? exception, Changes changes)
    {
        RGBDevice device = entry.Device;
        if ((device.ConnectionState != DeviceConnectionState.Connected) && (device.ConnectionState != DeviceConnectionState.Suspended)) return false;

        DeviceConnectionChangedEventArgs? args = device.ChangeConnectionState(DeviceConnectionState.Disconnected, reason, exception);
        if (args == null) return false;

        entry.DisconnectReason = reason;
        changes.AddConnectionChange(args);
        StartRemoveTimer(entry);

        _logger.DeviceDisconnected(exception, _provider.Name, device.Id, reason);
        return true;
    }

    private void RemoveEntry(DeviceEntry entry, Changes changes)
    {
        RGBDevice device = entry.Device;
        CancelRemoveTimer(entry);
        _entries.Remove(device.Id);

        changes.AddConnectionChange(device.ChangeConnectionState(DeviceConnectionState.Removed, ConnectionChangeReason.Removed));
        changes.Removed.Add(device);
        _logger.DeviceRemoved(_provider.Name, device.Id);
    }

    private void StartRemoveTimer(DeviceEntry entry)
    {
        CancelRemoveTimer(entry);

        TimeSpan removeAfter = _options.Watch.RemoveAfter;
        if (removeAfter == Timeout.InfiniteTimeSpan) return;

        int generation = entry.RemoveGeneration;
        entry.RemoveTimer = _options.TimeProvider.CreateTimer(_ => Post(new RemoveDueItem(entry, generation)), null, removeAfter, Timeout.InfiniteTimeSpan);
    }

    private static void CancelRemoveTimer(DeviceEntry entry)
    {
        entry.RemoveGeneration++;
        entry.RemoveTimer?.Dispose();
        entry.RemoveTimer = null;
    }

    private void PublishDevices(Changes changes)
    {
        // Consumers get them with their current state, their earlier changes are not raised
        changes.Unannounced.UnionWith(changes.Added);

        // Created and replaced in the same batch, it was never visible
        foreach (RGBDevice device in changes.Added.Intersect(changes.Removed).ToArray())
        {
            changes.Added.Remove(device);
            changes.Removed.Remove(device);
            changes.Disposals.Add(device);
        }

        changes.Disposals.AddRange(changes.Removed);
        if ((changes.Added.Count == 0) && (changes.Removed.Count == 0)) return;

        Devices = Devices.RemoveRange(changes.Removed).AddRange(changes.Added);
    }

    private void Raise(Changes changes)
    {
        foreach (DeviceConnectionChangedEventArgs args in changes.ConnectionChanges)
        {
            if (changes.Unannounced.Contains(args.Device.Implementation)) continue;

            args.Device.Implementation.RaiseConnectionChanged(args, ex => _logger.ProviderEventHandlerFailed(ex, _provider.Name, nameof(IRGBDevice.ConnectionChanged)));
            _provider.RaiseDeviceConnectionChanged(args);
        }

        if ((changes.Added.Count > 0) || (changes.Removed.Count > 0))
            _provider.RaiseDevicesChanged(new DevicesChangedEventArgs([.. changes.Added], [.. changes.Removed]));

        foreach (RGBDevice device in changes.Disposals)
            DisposeDevice(device);
    }

    private RGBDevice? TryCreateDevice(TDescriptor descriptor)
    {
        RGBDevice? device = null;
        try
        {
            if (descriptor.Id.Provider != _provider.Name) throw new InvalidOperationException($"The device id '{descriptor.Id}' does not belong to the provider '{_provider.Name}'.");
            if (!IsLoaded(descriptor)) return null;

            device = _provider.CreateDevice(descriptor);
            if (device.Id != descriptor.Id) throw new InvalidOperationException($"The device created for '{descriptor.Id}' has the id '{device.Id}'.");

            device.Provider = _provider;
            device.Initialize();

            _createFailures.Remove(descriptor.Id);
            _logger.DeviceAdded(_provider.Name, device.Id);
            return device;
        }
        catch (Exception ex)
        {
            // Polling watchers report it every few seconds, only the first failure in a row is an error
            int failures = _createFailures.GetValueOrDefault(descriptor.Id) + 1;
            _createFailures[descriptor.Id] = failures;
            if (failures == 1)
                _logger.DeviceCreateFailed(ex, _provider.Name, descriptor.Id);
            else
                _logger.DeviceCreateFailedAgain(ex, _provider.Name, descriptor.Id, failures);

            _provider.AddStartProblem(new ProviderProblem(descriptor.Id, ProviderProblemKind.DeviceFailed, $"Failed to create the device '{descriptor.Id}': {ex.Message}", ex));

            if (device != null)
                DisposeDevice(device);

            return null;
        }
    }

    private bool IsLoaded(TDescriptor descriptor)
        => ((_options.DeviceTypes & descriptor.DeviceType) != 0) && (_options.DeviceFilter?.Invoke(descriptor) ?? true);

    // Does not wait for a running write, the teardown does
    private void DisposeDevice(RGBDevice device)
    {
        Task disposal = DisposeDeviceAsync(device);
        if (disposal.IsCompleted) return;

        lock (_disposalLock)
        {
            _pendingDisposals.RemoveAll(x => x.IsCompleted);
            _pendingDisposals.Add(disposal);
        }
    }

    private async Task DisposeDeviceAsync(RGBDevice device)
    {
        try
        {
            await device.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.DeviceDisposeFailed(ex, _provider.Name, device.Id);
        }
    }

    #endregion

    private sealed class DeviceEntry(RGBDevice device, TDescriptor descriptor)
    {
        public RGBDevice Device { get; } = device;
        public TDescriptor Descriptor { get; set; } = descriptor;
        public ConnectionChangeReason DisconnectReason { get; set; }
        public ITimer? RemoveTimer { get; set; }
        public int RemoveGeneration { get; set; }
    }

    private sealed class ReconnectDelay
    {
        public int Failures { get; set; }
        public int RebindFailures { get; set; }
        public long Start { get; set; }
        public TimeSpan Wait { get; set; }
        public ITimer? Timer { get; set; }
    }

    /// <summary>
    /// Collects what a reconcile pass changed to raise the events after the lock is released.
    /// </summary>
    private sealed class Changes
    {
        public List<RGBDevice> Added { get; } = [];
        public List<RGBDevice> Removed { get; } = [];
        public List<RGBDevice> Disposals { get; } = [];
        public List<DeviceConnectionChangedEventArgs> ConnectionChanges { get; } = [];

        // Created in this batch, not known to the consumers before it
        public HashSet<RGBDevice> Unannounced { get; } = [];

        public void AddConnectionChange(DeviceConnectionChangedEventArgs? args)
        {
            if (args != null)
                ConnectionChanges.Add(args);
        }
    }

    private abstract record ReconcileItem;

    private sealed record WatcherItem(DeviceEvent<TDescriptor> Event, bool IsFirst) : ReconcileItem;

    private sealed record SessionLostItem(Exception? Reason) : ReconcileItem
    {
        public TaskCompletionSource Handled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed record WriteFailedItem(RGBDevice Device, UpdateResult Result) : ReconcileItem;

    private sealed record WriteSucceededItem(RGBDevice Device) : ReconcileItem;

    private sealed record RemoveDueItem(DeviceEntry Entry, int Generation) : ReconcileItem;
}
