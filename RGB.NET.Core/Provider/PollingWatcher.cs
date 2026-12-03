using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace RGB.NET.Core.Provider;

/// <inheritdoc />
/// <summary>
/// Represents a watcher that enumerates the devices in a fixed interval.
/// </summary>
/// <remarks>
/// It is meant for SDKs that do not report changes.
/// </remarks>
/// <typeparam name="TDescriptor">The type of the device descriptor.</typeparam>
public sealed class PollingWatcher<TDescriptor> : DeviceWatcher<TDescriptor>
    where TDescriptor : DeviceDescriptor
{
    #region Properties & Fields

    private readonly Func<CancellationToken, ValueTask<ImmutableArray<TDescriptor>>> _enumerate;
    private readonly TimeSpan _interval;
    private readonly TimeProvider _timeProvider;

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
    protected override async IAsyncEnumerable<DeviceEvent<TDescriptor>> WatchCoreAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        while (true)
        {
            yield return new DeviceEvent<TDescriptor>.Snapshot(await _enumerate(cancellationToken).ConfigureAwait(false));
            await Task.Delay(_interval, _timeProvider, cancellationToken).ConfigureAwait(false);
        }
    }

    #endregion
}
