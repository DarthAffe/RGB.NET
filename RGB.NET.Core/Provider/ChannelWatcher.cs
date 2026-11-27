using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace RGB.NET.Core.Provider;

/// <summary>
/// Represents a watcher that reports the changes pushed into it, for example from the device callbacks of an SDK.
/// </summary>
/// <remarks>
/// Changes pushed while nobody is watching are dropped, since every enumeration starts with a fresh enumeration of the devices.
/// </remarks>
/// <typeparam name="TDescriptor">The type of the device descriptor.</typeparam>
public sealed class ChannelWatcher<TDescriptor> : IDeviceWatcher<TDescriptor>
    where TDescriptor : DeviceDescriptor
{
    #region Properties & Fields

    private readonly Func<CancellationToken, ValueTask<ImmutableArray<TDescriptor>>> _enumerate;
    private readonly CancellationTokenSource _disposeCts = new();

    // null is a request for a fresh snapshot
    private Channel<DeviceEvent<TDescriptor>?>? _channel;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="ChannelWatcher{TDescriptor}"/> class.
    /// </summary>
    /// <param name="enumerate">The function enumerating all present devices. Its exceptions end the enumeration.</param>
    public ChannelWatcher(Func<CancellationToken, ValueTask<ImmutableArray<TDescriptor>>> enumerate)
    {
        ArgumentNullException.ThrowIfNull(enumerate);

        this._enumerate = enumerate;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Reports that the specified device was found. It's safe to call from any thread and never blocks.
    /// </summary>
    /// <param name="descriptor">The description of the device.</param>
    public void Arrive(TDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);

        Write(new DeviceEvent<TDescriptor>.Arrived(descriptor));
    }

    /// <summary>
    /// Reports that the specified device is gone. It's safe to call from any thread and never blocks.
    /// </summary>
    /// <param name="id">The id of the device.</param>
    public void Depart(DeviceId id) => Write(new DeviceEvent<TDescriptor>.Departed(id));

    /// <summary>
    /// Enumerates the devices again and reports the result as a snapshot, for example after the SDK reported that its device list changed.
    /// It's safe to call from any thread and never blocks.
    /// </summary>
    public void RequestSnapshot() => Write(null);

    private void Write(DeviceEvent<TDescriptor>? deviceEvent) => Volatile.Read(ref _channel)?.Writer.TryWrite(deviceEvent);

    /// <inheritdoc />
    public IAsyncEnumerable<DeviceEvent<TDescriptor>> WatchAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposeCts.IsCancellationRequested, this);

        return WatchCoreAsync(cancellationToken);
    }

    private async IAsyncEnumerable<DeviceEvent<TDescriptor>> WatchCoreAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _disposeCts.Token);

        // opened before the enumeration, so nothing pushed while it runs is lost
        Channel<DeviceEvent<TDescriptor>?> channel = Channel.CreateUnbounded<DeviceEvent<TDescriptor>?>(new UnboundedChannelOptions { SingleReader = true });
        Interlocked.Exchange(ref _channel, channel)?.Writer.TryComplete();

        try
        {
            yield return new DeviceEvent<TDescriptor>.Snapshot(await _enumerate(cts.Token).ConfigureAwait(false));

            await foreach (DeviceEvent<TDescriptor>? deviceEvent in channel.Reader.ReadAllAsync(cts.Token).ConfigureAwait(false))
                yield return deviceEvent ?? new DeviceEvent<TDescriptor>.Snapshot(await _enumerate(cts.Token).ConfigureAwait(false));
        }
        finally
        {
            Interlocked.CompareExchange(ref _channel, null, channel);
        }
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        _disposeCts.Cancel();
        Interlocked.Exchange(ref _channel, null)?.Writer.TryComplete();
        return ValueTask.CompletedTask;
    }

    #endregion
}
