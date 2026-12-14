using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace RGB.NET.Core.Provider;

/// <inheritdoc />
/// <summary>
/// Represents a watcher that reports the changes pushed into it.
/// </summary>
/// <remarks>
/// They usually come from the device callbacks of an SDK.
/// Changes pushed while nobody is watching are dropped, since every enumeration starts with a fresh enumeration of the devices.
/// </remarks>
/// <typeparam name="TDescriptor">The type of the device descriptor.</typeparam>
public sealed class ChannelWatcher<TDescriptor> : DeviceWatcher<TDescriptor>
    where TDescriptor : DeviceDescriptor
{
    #region Properties & Fields

    private readonly Func<CancellationToken, ValueTask<ImmutableArray<TDescriptor>>> _enumerate;

    // null requests a fresh snapshot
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
    /// Reports that the specified device was found.
    /// </summary>
    /// <remarks>
    /// It is safe to call from any thread and never blocks.
    /// </remarks>
    /// <param name="descriptor">The description of the device.</param>
    public void Arrive(TDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);

        Write(new DeviceEvent<TDescriptor>.Arrived(descriptor));
    }

    /// <summary>
    /// Reports that the specified device is gone.
    /// </summary>
    /// <remarks>
    /// It is safe to call from any thread and never blocks.
    /// </remarks>
    /// <param name="id">The id of the device.</param>
    public void Depart(DeviceId id) => Write(new DeviceEvent<TDescriptor>.Departed(id));

    /// <summary>
    /// Enumerates the devices again and reports the result as a snapshot.
    /// </summary>
    /// <remarks>
    /// Use it if the SDK reports that its device list changed.
    /// It is safe to call from any thread and never blocks.
    /// </remarks>
    public void RequestSnapshot() => Write(null);

    private void Write(DeviceEvent<TDescriptor>? deviceEvent) => Volatile.Read(ref _channel)?.Writer.TryWrite(deviceEvent);

    /// <inheritdoc />
    protected override async IAsyncEnumerable<DeviceEvent<TDescriptor>> WatchCoreAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // Opened before the enumeration, so nothing pushed meanwhile is lost
        Channel<DeviceEvent<TDescriptor>?> channel = Channel.CreateUnbounded<DeviceEvent<TDescriptor>?>(new UnboundedChannelOptions { SingleReader = true });
        Interlocked.Exchange(ref _channel, channel)?.Writer.TryComplete();

        try
        {
            yield return new DeviceEvent<TDescriptor>.Snapshot(await _enumerate(cancellationToken).ConfigureAwait(false));

            await foreach (DeviceEvent<TDescriptor>? deviceEvent in channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
                yield return deviceEvent ?? new DeviceEvent<TDescriptor>.Snapshot(await _enumerate(cancellationToken).ConfigureAwait(false));
        }
        finally
        {
            Interlocked.CompareExchange(ref _channel, null, channel);
        }
    }

    /// <inheritdoc />
    protected override ValueTask OnDisposedAsync()
    {
        Interlocked.Exchange(ref _channel, null)?.Writer.TryComplete();
        return ValueTask.CompletedTask;
    }

    #endregion
}
