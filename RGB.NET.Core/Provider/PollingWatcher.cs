using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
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
/// A device that is missing from an enumeration is still reported as present until it was missing from the specified number of enumerations in a row,
/// so a single lost answer of a network device does not disconnect it.
/// </remarks>
/// <typeparam name="TDescriptor">The type of the device descriptor.</typeparam>
public sealed class PollingWatcher<TDescriptor> : DeviceWatcher<TDescriptor>
    where TDescriptor : DeviceDescriptor
{
    #region Properties & Fields

    private readonly Func<CancellationToken, ValueTask<ImmutableArray<TDescriptor>>> _enumerate;
    private readonly TimeSpan _interval;
    private readonly TimeProvider _timeProvider;

    private readonly int _missesUntilDeparted;
    private readonly Dictionary<DeviceId, (TDescriptor Descriptor, int Misses)> _known = [];

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="PollingWatcher{TDescriptor}"/> class.
    /// </summary>
    /// <param name="enumerate">The function enumerating all present devices. Its exceptions end the enumeration.</param>
    /// <param name="interval">The time between the end of an enumeration and the start of the next one.</param>
    /// <param name="timeProvider">The time provider used for the interval. If <c>null</c> <see cref="TimeProvider.System"/> is used.</param>
    /// <param name="missesUntilDeparted">The number of enumerations in a row a device has to be missing from to be reported as departed.</param>
    public PollingWatcher(Func<CancellationToken, ValueTask<ImmutableArray<TDescriptor>>> enumerate, TimeSpan interval, TimeProvider? timeProvider = null, int missesUntilDeparted = 2)
    {
        ArgumentNullException.ThrowIfNull(enumerate);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(interval, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(missesUntilDeparted, 1);

        this._enumerate = enumerate;
        this._interval = interval;
        this._timeProvider = timeProvider ?? TimeProvider.System;
        this._missesUntilDeparted = missesUntilDeparted;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override async IAsyncEnumerable<DeviceEvent<TDescriptor>> WatchCoreAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        while (true)
        {
            yield return new DeviceEvent<TDescriptor>.Snapshot(KeepMissing(await _enumerate(cancellationToken).ConfigureAwait(false)));
            await Task.Delay(_interval, _timeProvider, cancellationToken).ConfigureAwait(false);
        }
    }

    // The counts outlive an enumeration, so a fresh snapshot does not disconnect a device that missed one answer
    private ImmutableArray<TDescriptor> KeepMissing(ImmutableArray<TDescriptor> present)
    {
        if (_missesUntilDeparted == 1) return present;

        HashSet<DeviceId> found = [];
        foreach (TDescriptor descriptor in present)
        {
            found.Add(descriptor.Id);
            _known[descriptor.Id] = (descriptor, 0);
        }

        if (found.Count == _known.Count) return present;

        ImmutableArray<TDescriptor>.Builder snapshot = ImmutableArray.CreateBuilder<TDescriptor>();
        snapshot.AddRange(present);
        foreach ((DeviceId id, (TDescriptor descriptor, int misses)) in _known.ToArray())
        {
            if (found.Contains(id)) continue;

            if ((misses + 1) >= _missesUntilDeparted)
                _known.Remove(id);
            else
            {
                _known[id] = (descriptor, misses + 1);
                snapshot.Add(descriptor);
            }
        }

        return snapshot.ToImmutable();
    }

    #endregion
}
