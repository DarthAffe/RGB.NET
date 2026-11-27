using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace RGB.NET.Core.Provider;

/// <summary>
/// Represents a watcher for a fixed list of configured devices, for example network devices set up by address.
/// An optional probe checks if the devices are reachable.
/// </summary>
/// <typeparam name="TDescriptor">The type of the device descriptor.</typeparam>
public sealed class StaticWatcher<TDescriptor> : IDeviceWatcher<TDescriptor>
    where TDescriptor : DeviceDescriptor
{
    #region Properties & Fields

    private readonly ImmutableArray<TDescriptor> _configured;
    private readonly Func<TDescriptor, CancellationToken, ValueTask<bool>>? _probe;
    private readonly TimeSpan _probeInterval;
    private readonly TimeProvider _timeProvider = TimeProvider.System;
    private readonly CancellationTokenSource _disposeCts = new();

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="StaticWatcher{TDescriptor}"/> class.
    /// All configured devices are reported as present and the enumeration completes after that.
    /// </summary>
    /// <param name="configured">The configured devices.</param>
    public StaticWatcher(ImmutableArray<TDescriptor> configured)
    {
        if (configured.IsDefault) throw new ArgumentException("The configured devices can't be a default array.", nameof(configured));

        this._configured = configured;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="StaticWatcher{TDescriptor}"/> class.
    /// Only the configured devices that pass the probe are reported as present. A device that fails it later is reported as departed and arrives again once it passes.
    /// </summary>
    /// <param name="configured">The configured devices.</param>
    /// <param name="probe">The function checking if a device is reachable. If it throws the device counts as unreachable.</param>
    /// <param name="probeInterval">The time between the end of a probe of all devices and the start of the next one.</param>
    /// <param name="timeProvider">The time provider used for the interval. If <c>null</c> <see cref="TimeProvider.System"/> is used.</param>
    public StaticWatcher(ImmutableArray<TDescriptor> configured, Func<TDescriptor, CancellationToken, ValueTask<bool>> probe, TimeSpan probeInterval, TimeProvider? timeProvider = null)
        : this(configured)
    {
        ArgumentNullException.ThrowIfNull(probe);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(probeInterval, TimeSpan.Zero);

        this._probe = probe;
        this._probeInterval = probeInterval;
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
        if (_probe == null)
        {
            yield return new DeviceEvent<TDescriptor>.Snapshot(_configured);
            yield break;
        }

        using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _disposeCts.Token);

        bool[] present = await ProbeAllAsync(_probe, cts.Token).ConfigureAwait(false);
        ImmutableArray<TDescriptor>.Builder snapshot = ImmutableArray.CreateBuilder<TDescriptor>(_configured.Length);
        for (int i = 0; i < present.Length; i++)
            if (present[i])
                snapshot.Add(_configured[i]);

        yield return new DeviceEvent<TDescriptor>.Snapshot(snapshot.DrainToImmutable());

        while (true)
        {
            await Task.Delay(_probeInterval, _timeProvider, cts.Token).ConfigureAwait(false);

            bool[] current = await ProbeAllAsync(_probe, cts.Token).ConfigureAwait(false);
            for (int i = 0; i < current.Length; i++)
            {
                if (current[i] == present[i]) continue;

                yield return current[i]
                                 ? new DeviceEvent<TDescriptor>.Arrived(_configured[i])
                                 : new DeviceEvent<TDescriptor>.Departed(_configured[i].Id);
            }

            present = current;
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

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        _disposeCts.Cancel();
        return ValueTask.CompletedTask;
    }

    #endregion
}
