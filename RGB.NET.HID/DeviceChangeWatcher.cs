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

/// <inheritdoc />
/// <summary>
/// Represents a watcher that enumerates the devices whenever the USB, HID or serial devices of the system change.
/// </summary>
/// <remarks>
/// It is meant for SDKs and services that find the devices themselves but do not report changes, or not reliably.
/// A snapshot is reported on start, after the device list of the system stayed unchanged for the debounce, when it is requested
/// and after the fallback interval passed without one, which catches what the system does not report, for example a device the SDK only finds later.
/// </remarks>
/// <typeparam name="TDescriptor">The type of the device descriptor.</typeparam>
public sealed class DeviceChangeWatcher<TDescriptor> : DeviceWatcher<TDescriptor>
    where TDescriptor : DeviceDescriptor
{
    #region Properties & Fields

    private readonly IHidDeviceList _deviceList;
    private readonly Func<CancellationToken, ValueTask<ImmutableArray<TDescriptor>>> _enumerate;

    private readonly TimeSpan _fallbackInterval;
    private readonly TimeSpan _debounce;
    private readonly TimeProvider _timeProvider;

    private Signals? _signals;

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
    /// <param name="options">The options of the watcher. If <c>null</c> the defaults are used.</param>
    public DeviceChangeWatcher(Func<CancellationToken, ValueTask<ImmutableArray<TDescriptor>>> enumerate, TimeSpan fallbackInterval, DeviceChangeWatcherOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(enumerate);
        if ((fallbackInterval <= TimeSpan.Zero) && (fallbackInterval != Timeout.InfiniteTimeSpan))
            throw new ArgumentOutOfRangeException(nameof(fallbackInterval), fallbackInterval, "The fallback interval needs to be positive or infinite.");

        options ??= new DeviceChangeWatcherOptions();
        ArgumentOutOfRangeException.ThrowIfLessThan(options.Debounce, TimeSpan.Zero, nameof(options.Debounce));
        ArgumentNullException.ThrowIfNull(options.TimeProvider, nameof(options.TimeProvider));

        this._deviceList = options.DeviceList ?? HidDeviceLists.Current;
        this._enumerate = enumerate;
        this._fallbackInterval = fallbackInterval;
        this._debounce = options.Debounce;
        this._timeProvider = options.TimeProvider;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Enumerates the devices again right away and reports the result as a snapshot.
    /// </summary>
    /// <remarks>
    /// Use it if the SDK reports that its devices changed.
    /// A change of the device list waiting for the debounce is still enumerated once the debounce passed, in case the SDK does not see the device yet.
    /// It is safe to call from any thread and never blocks.
    /// Requests while nobody is watching are dropped, since every enumeration starts with a snapshot.
    /// </remarks>
    public void RequestSnapshot() => Volatile.Read(ref _signals)?.Request();

    /// <inheritdoc />
    protected override async IAsyncEnumerable<DeviceEvent<TDescriptor>> WatchCoreAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        Signals signals = new();
        EventHandler onChanged = (_, _) => signals.Change();

        // Opened and subscribed before the enumeration, so nothing changing meanwhile is lost
        Interlocked.Exchange(ref _signals, signals);
        _deviceList.Changed += onChanged;
        try
        {
            yield return await EnumerateAsync(cancellationToken).ConfigureAwait(false);

            // Plugging in a device changes the list multiple times, so a change is only enumerated once the list stayed unchanged for the debounce
            bool isDebouncing = false;
            while (true)
            {
                if (await signals.WaitAsync(isDebouncing ? _debounce : _fallbackInterval, _timeProvider, cancellationToken).ConfigureAwait(false))
                {
                    // Every change starts the debounce over
                    if (signals.TakeChange())
                        isDebouncing = true;

                    // A request is enumerated right away, a change behind it is still enumerated after the debounce, since the SDK might not see the device yet
                    if (!signals.TakeRequest())
                        continue;
                }
                else
                    isDebouncing = false;

                yield return await EnumerateAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _deviceList.Changed -= onChanged;
            Interlocked.CompareExchange(ref _signals, null, signals);
        }
    }

    private async ValueTask<DeviceEvent<TDescriptor>> EnumerateAsync(CancellationToken cancellationToken)
        => new DeviceEvent<TDescriptor>.Snapshot(await _enumerate(cancellationToken).ConfigureAwait(false));

    #endregion

    /// <summary>
    /// Holds the requests and changes since the watcher took them the last time.
    /// </summary>
    /// <remarks>
    /// The channel only wakes the watcher up, the flags tell what happened, so a request and a change never replace each other.
    /// </remarks>
    private sealed class Signals
    {
        #region Properties & Fields

        // One pending wake up is enough, every snapshot enumerates everything
        private readonly Channel<bool> _wakeUp = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });

        private int _isRequested;
        private int _isChanged;

        #endregion

        #region Methods

        internal void Request()
        {
            Volatile.Write(ref _isRequested, 1);
            _wakeUp.Writer.TryWrite(true);
        }

        internal void Change()
        {
            Volatile.Write(ref _isChanged, 1);
            _wakeUp.Writer.TryWrite(true);
        }

        internal bool TakeRequest() => Interlocked.Exchange(ref _isRequested, 0) == 1;

        internal bool TakeChange() => Interlocked.Exchange(ref _isChanged, 0) == 1;

        /// <summary>
        /// Waits until a request or change wakes the watcher up.
        /// </summary>
        /// <param name="timeout">The time to wait at most; <see cref="Timeout.InfiniteTimeSpan"/> to wait until something happens.</param>
        /// <param name="timeProvider">The time provider of the timeout.</param>
        /// <param name="cancellationToken">The token to stop waiting.</param>
        /// <returns><c>true</c> if the watcher was woken up; <c>false</c> if the timeout passed before.</returns>
        internal async ValueTask<bool> WaitAsync(TimeSpan timeout, TimeProvider timeProvider, CancellationToken cancellationToken)
        {
            if (_wakeUp.Reader.TryRead(out _)) return true;
            if (timeout == TimeSpan.Zero) return false;

            if (timeout == Timeout.InfiniteTimeSpan)
            {
                await _wakeUp.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
                return true;
            }

            using CancellationTokenSource timeoutSource = new(timeout, timeProvider);
            using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);
            try
            {
                await _wakeUp.Reader.ReadAsync(linked.Token).ConfigureAwait(false);
                return true;
            }
            catch (OperationCanceledException) when (timeoutSource.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
            {
                return false;
            }
        }

        #endregion
    }
}
