using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.HID;

/// <summary>
/// Represents a watcher that enumerates the devices whenever the USB, HID or serial devices of the system change.
/// It's meant for SDKs and services that find the devices themselves but don't report changes, or not reliably.
/// </summary>
/// <remarks>
/// A snapshot is reported on start, after the device list of the system stayed unchanged for the debounce, when it's requested
/// and after the fallback interval passed without one, which catches what the system doesn't report, for example a device the SDK only finds later.
/// </remarks>
/// <typeparam name="TDescriptor">The type of the device descriptor.</typeparam>
public sealed class DeviceChangeWatcher<TDescriptor> : DeviceWatcher<TDescriptor>
    where TDescriptor : DeviceDescriptor
{
    #region Constants

    private static readonly TimeSpan DEFAULT_DEBOUNCE = TimeSpan.FromMilliseconds(500);

    #endregion

    #region Properties & Fields

    private readonly IHidDeviceList _deviceList;
    private readonly Func<CancellationToken, ValueTask<ImmutableArray<TDescriptor>>> _enumerate;
    private readonly TimeSpan _fallbackInterval;
    private readonly TimeSpan _debounce;
    private readonly TimeProvider _timeProvider;

    // true is a requested snapshot, false a change of the device list
    private Channel<bool>? _signals;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="DeviceChangeWatcher{TDescriptor}"/> class.
    /// </summary>
    /// <param name="enumerate">The function enumerating all present devices. Its exceptions end the enumeration.</param>
    /// <param name="fallbackInterval">
    /// The time after the last snapshot a new one is reported if nothing else caused one, usually <see cref="DeviceWatchOptions.FallbackPollInterval"/>.
    /// <see cref="Timeout.InfiniteTimeSpan"/> disables it.
    /// </param>
    /// <param name="debounce">The time the device list has to stay unchanged before a new snapshot is reported. If <c>null</c> 500ms are used.</param>
    /// <param name="timeProvider">The time provider used for the debounce and the fallback interval. If <c>null</c> <see cref="TimeProvider.System"/> is used.</param>
    public DeviceChangeWatcher(Func<CancellationToken, ValueTask<ImmutableArray<TDescriptor>>> enumerate, TimeSpan fallbackInterval, TimeSpan? debounce = null, TimeProvider? timeProvider = null)
        : this(LocalHidDeviceList.Instance, enumerate, fallbackInterval, debounce, timeProvider)
    { }

    internal DeviceChangeWatcher(IHidDeviceList deviceList, Func<CancellationToken, ValueTask<ImmutableArray<TDescriptor>>> enumerate, TimeSpan fallbackInterval,
                                 TimeSpan? debounce = null, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(deviceList);
        ArgumentNullException.ThrowIfNull(enumerate);
        if ((fallbackInterval <= TimeSpan.Zero) && (fallbackInterval != Timeout.InfiniteTimeSpan))
            throw new ArgumentOutOfRangeException(nameof(fallbackInterval), fallbackInterval, "The fallback interval needs to be positive or infinite.");
        if (debounce != null)
            ArgumentOutOfRangeException.ThrowIfLessThan(debounce.Value, TimeSpan.Zero, nameof(debounce));

        this._deviceList = deviceList;
        this._enumerate = enumerate;
        this._fallbackInterval = fallbackInterval;
        this._debounce = debounce ?? DEFAULT_DEBOUNCE;
        this._timeProvider = timeProvider ?? TimeProvider.System;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Enumerates the devices again right away and reports the result as a snapshot, for example after the SDK reported that its devices changed.
    /// It's safe to call from any thread and never blocks. Requests while nobody is watching are dropped, since every enumeration starts with a snapshot.
    /// </summary>
    public void RequestSnapshot() => Volatile.Read(ref _signals)?.Writer.TryWrite(true);

    /// <inheritdoc />
    protected override async IAsyncEnumerable<DeviceEvent<TDescriptor>> WatchCoreAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // one pending signal is enough, every snapshot enumerates everything
        Channel<bool> signals = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });
        EventHandler onChanged = (_, _) => signals.Writer.TryWrite(false);

        // opened and subscribed before the enumeration, so nothing changing while it runs is lost
        Interlocked.Exchange(ref _signals, signals);
        _deviceList.Changed += onChanged;
        try
        {
            yield return await EnumerateAsync(cancellationToken).ConfigureAwait(false);

            while (true)
            {
                bool? signal = await WaitForSignalAsync(signals.Reader, cancellationToken).ConfigureAwait(false);

                // plugging in a device changes the list multiple times, so wait until it's quiet
                if (signal == false)
                    do await Task.Delay(_debounce, _timeProvider, cancellationToken).ConfigureAwait(false);
                    while (signals.Reader.TryRead(out _));

                yield return await EnumerateAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _deviceList.Changed -= onChanged;
            Interlocked.CompareExchange(ref _signals, null, signals);
        }
    }

    /// <summary>
    /// Waits for the next signal.
    /// </summary>
    /// <returns>The signal; <c>null</c> if the fallback interval passed without one.</returns>
    private async ValueTask<bool?> WaitForSignalAsync(ChannelReader<bool> signals, CancellationToken cancellationToken)
    {
        if (_fallbackInterval == Timeout.InfiniteTimeSpan)
            return await signals.ReadAsync(cancellationToken).ConfigureAwait(false);

        using CancellationTokenSource fallback = new(_fallbackInterval, _timeProvider);
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, fallback.Token);
        try
        {
            return await signals.ReadAsync(linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (fallback.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    private async ValueTask<DeviceEvent<TDescriptor>> EnumerateAsync(CancellationToken cancellationToken)
        => new DeviceEvent<TDescriptor>.Snapshot(await _enumerate(cancellationToken).ConfigureAwait(false));

    #endregion
}
