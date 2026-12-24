using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Provider;

namespace RGB.NET.HID.Tests;

/// <summary>
/// Reads the events of a watcher step by step. Disposing it disposes the watcher first, so a pending read ends.
/// </summary>
internal sealed class WatchReader : IAsyncDisposable
{
    private static readonly TimeSpan TIMEOUT = TimeSpan.FromSeconds(10);

    private readonly IDeviceWatcher<TestDescriptor> _watcher;
    private readonly IAsyncEnumerator<DeviceEvent<TestDescriptor>> _enumerator;
    private Task<bool> _pending;

    public WatchReader(IDeviceWatcher<TestDescriptor> watcher, CancellationToken cancellationToken = default)
    {
        this._watcher = watcher;
        this._enumerator = watcher.WatchAsync(cancellationToken).GetAsyncEnumerator();
    }

    /// <summary>
    /// Gets a bool indicating if the next read is still waiting. Starts the read if needed.
    /// </summary>
    public bool IsPending => !MoveNext().IsCompleted;

    private Task<bool> MoveNext() => _pending ??= _enumerator.MoveNextAsync().AsTask();

    public async Task<string[]> NextSnapshotAsync()
    {
        try
        {
            Assert.IsTrue(await MoveNext().WaitAsync(TIMEOUT), "The enumeration completed.");
        }
        finally
        {
            _pending = null;
        }

        return [.. Assert.IsInstanceOfType<DeviceEvent<TestDescriptor>.Snapshot>(_enumerator.Current).Present.Select(x => x.Key)];
    }

    public async ValueTask DisposeAsync()
    {
        await _watcher.DisposeAsync();

        if (_pending != null)
            try { await _pending.WaitAsync(TIMEOUT); }
            catch (OperationCanceledException) { }

        await _enumerator.DisposeAsync();
    }
}
