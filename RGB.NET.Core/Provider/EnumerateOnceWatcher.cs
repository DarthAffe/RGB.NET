using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace RGB.NET.Core.Provider;

/// <inheritdoc />
/// <summary>
/// Represents a watcher that enumerates the devices once per enumeration and does not report any changes after that.
/// </summary>
/// <typeparam name="TDescriptor">The type of the device descriptor.</typeparam>
public sealed class EnumerateOnceWatcher<TDescriptor> : DeviceWatcher<TDescriptor>
    where TDescriptor : DeviceDescriptor
{
    #region Properties & Fields

    private readonly Func<CancellationToken, ValueTask<ImmutableArray<TDescriptor>>> _enumerate;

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
    protected override async IAsyncEnumerable<DeviceEvent<TDescriptor>> WatchCoreAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        yield return new DeviceEvent<TDescriptor>.Snapshot(await _enumerate(cancellationToken).ConfigureAwait(false));
    }

    #endregion
}
