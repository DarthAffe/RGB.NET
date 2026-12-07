using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace RGB.NET.Core.Provider;

/// <inheritdoc />
/// <summary>
/// Represents a watcher for a fixed list of configured devices.
/// </summary>
/// <remarks>
/// An optional probe checks whether the devices are reachable.
/// </remarks>
/// <typeparam name="TDescriptor">The type of the device descriptor.</typeparam>
public sealed class StaticWatcher<TDescriptor> : DeviceWatcher<TDescriptor>
    where TDescriptor : DeviceDescriptor
{
    #region Properties & Fields

    private readonly ImmutableArray<TDescriptor> _configured;

    private readonly Func<TDescriptor, CancellationToken, ValueTask<bool>>? _probe;
    private readonly TimeSpan _probeInterval;
    private readonly TimeProvider _timeProvider = TimeProvider.System;

    private readonly int _missesUntilDeparted = 1;
    private readonly bool[] _reported;
    private readonly int[] _misses;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="StaticWatcher{TDescriptor}"/> class.
    /// </summary>
    /// <remarks>
    /// All configured devices are reported as present and the enumeration completes after that.
    /// </remarks>
    /// <param name="configured">The configured devices.</param>
    public StaticWatcher(ImmutableArray<TDescriptor> configured)
    {
        if (configured.IsDefault) throw new ArgumentException("The configured devices cannot be a default array.", nameof(configured));

        this._configured = configured;
        this._reported = new bool[configured.Length];
        this._misses = new int[configured.Length];
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="StaticWatcher{TDescriptor}"/> class.
    /// </summary>
    /// <remarks>
    /// Only the configured devices that pass the probe are reported as present.
    /// A device that fails it the specified number of times in a row is reported as departed and arrives again once it passes.
    /// </remarks>
    /// <param name="configured">The configured devices.</param>
    /// <param name="probe">The function checking if a device is reachable. If it throws the device counts as unreachable.</param>
    /// <param name="probeInterval">The time between the end of a probe of all devices and the start of the next one.</param>
    /// <param name="timeProvider">The time provider used for the interval. If <c>null</c> <see cref="TimeProvider.System"/> is used.</param>
    /// <param name="missesUntilDeparted">The number of probes in a row a reported device has to fail to be reported as departed.</param>
    public StaticWatcher(ImmutableArray<TDescriptor> configured, Func<TDescriptor, CancellationToken, ValueTask<bool>> probe, TimeSpan probeInterval, TimeProvider? timeProvider = null,
                         int missesUntilDeparted = 2)
        : this(configured)
    {
        ArgumentNullException.ThrowIfNull(probe);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(probeInterval, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(missesUntilDeparted, 1);

        this._probe = probe;
        this._probeInterval = probeInterval;
        this._timeProvider = timeProvider ?? TimeProvider.System;
        this._missesUntilDeparted = missesUntilDeparted;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override async IAsyncEnumerable<DeviceEvent<TDescriptor>> WatchCoreAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (_probe == null)
        {
            yield return new DeviceEvent<TDescriptor>.Snapshot(_configured);
            yield break;
        }

        Update(await ProbeAllAsync(_probe, cancellationToken).ConfigureAwait(false));
        ImmutableArray<TDescriptor>.Builder snapshot = ImmutableArray.CreateBuilder<TDescriptor>(_configured.Length);
        for (int i = 0; i < _reported.Length; i++)
            if (_reported[i])
                snapshot.Add(_configured[i]);

        yield return new DeviceEvent<TDescriptor>.Snapshot(snapshot.DrainToImmutable());

        while (true)
        {
            await Task.Delay(_probeInterval, _timeProvider, cancellationToken).ConfigureAwait(false);

            bool[] previous = [.. _reported];
            Update(await ProbeAllAsync(_probe, cancellationToken).ConfigureAwait(false));
            for (int i = 0; i < _reported.Length; i++)
            {
                if (_reported[i] == previous[i]) continue;

                yield return _reported[i]
                                 ? new DeviceEvent<TDescriptor>.Arrived(_configured[i])
                                 : new DeviceEvent<TDescriptor>.Departed(_configured[i].Id);
            }
        }
    }

    // The counts outlive an enumeration, so a fresh snapshot does not disconnect a device that failed one probe
    private void Update(bool[] passed)
    {
        for (int i = 0; i < passed.Length; i++)
        {
            _misses[i] = passed[i] ? 0 : Math.Min(_misses[i] + 1, _missesUntilDeparted);
            _reported[i] = passed[i] || (_reported[i] && (_misses[i] < _missesUntilDeparted));
        }
    }

    private Task<bool[]> ProbeAllAsync(Func<TDescriptor, CancellationToken, ValueTask<bool>> probe, CancellationToken cancellationToken)
    {
        Task<bool>[] probes = new Task<bool>[_configured.Length];
        for (int i = 0; i < probes.Length; i++)
            probes[i] = ProbeAsync(probe, _configured[i], cancellationToken);

        return Task.WhenAll(probes);
    }

    private static async Task<bool> ProbeAsync(Func<TDescriptor, CancellationToken, ValueTask<bool>> probe, TDescriptor descriptor, CancellationToken cancellationToken)
    {
        try
        {
            return await probe(descriptor, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    #endregion
}
