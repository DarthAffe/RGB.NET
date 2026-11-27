using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace RGB.NET.Core.Provider;

/// <summary>
/// Represents a watcher that enumerates the devices in a fixed interval. It's meant for SDKs that don't report changes.
/// </summary>
/// <typeparam name="TDescriptor">The type of the device descriptor.</typeparam>
public sealed class PollingWatcher<TDescriptor> : IDeviceWatcher<TDescriptor>
    where TDescriptor : DeviceDescriptor
{
    #region Properties & Fields

    private readonly Func<CancellationToken, ValueTask<ImmutableArray<TDescriptor>>> _enumerate;
    private readonly TimeSpan _interval;
    private readonly TimeProvider _timeProvider;
    private readonly CancellationTokenSource _disposeCts = new();

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="PollingWatcher{TDescriptor}"/> class.
    /// </summary>
    /// <param name="enumerate">The function enumerating all present devices. Its exceptions end the enumeration.</param>
    /// <param name="interval">The time between the end of an enumeration and the start of the next one.</param>
    /// <param name="timeProvider">The time provider used for the interval. If <c>null</c> <see cref="TimeProvider.System"/> is used.</param>
    public PollingWatcher(Func<CancellationToken, ValueTask<ImmutableArray<TDescriptor>>> enumerate, TimeSpan interval, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(enumerate);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(interval, TimeSpan.Zero);

        this._enumerate = enumerate;
        this._interval = interval;
        this._timeProvider = timeProvider ?? TimeProvider.System;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    public IAsyncEnumerable<DeviceEvent<TDescriptor>> WatchAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposeCts.IsCancellationRequested, this);

        return WatchCoreAsync(cancellationToken);
    }

    private async IAsyncEnumerable<DeviceEvent<TDescriptor>> WatchCoreAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _disposeCts.Token);

        while (true)
        {
            yield return new DeviceEvent<TDescriptor>.Snapshot(await _enumerate(cts.Token).ConfigureAwait(false));
            await Task.Delay(_interval, _timeProvider, cts.Token).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        _disposeCts.Cancel();
        return ValueTask.CompletedTask;
    }

    #endregion
}
