using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace RGB.NET.Core.Provider;

/// <summary>
/// Represents a watcher that enumerates the devices once per enumeration and doesn't report any changes after that.
/// </summary>
/// <typeparam name="TDescriptor">The type of the device descriptor.</typeparam>
public sealed class EnumerateOnceWatcher<TDescriptor> : IDeviceWatcher<TDescriptor>
    where TDescriptor : DeviceDescriptor
{
    #region Properties & Fields

    private readonly Func<CancellationToken, ValueTask<ImmutableArray<TDescriptor>>> _enumerate;
    private readonly CancellationTokenSource _disposeCts = new();

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="EnumerateOnceWatcher{TDescriptor}"/> class.
    /// </summary>
    /// <param name="enumerate">The function enumerating all present devices. Its exceptions end the enumeration.</param>
    public EnumerateOnceWatcher(Func<CancellationToken, ValueTask<ImmutableArray<TDescriptor>>> enumerate)
    {
        ArgumentNullException.ThrowIfNull(enumerate);

        this._enumerate = enumerate;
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

        yield return new DeviceEvent<TDescriptor>.Snapshot(await _enumerate(cts.Token).ConfigureAwait(false));
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        _disposeCts.Cancel();
        return ValueTask.CompletedTask;
    }

    #endregion
}
