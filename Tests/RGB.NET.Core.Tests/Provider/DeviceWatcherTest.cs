using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Provider;
using RGB.NET.Core.Tests.TestDevices;

namespace RGB.NET.Core.Tests.Provider;

[TestClass]
public class DeviceWatcherTest
{
    #region Tests

    [TestMethod]
    public async Task DisposeCancelsTheRunningEnumeration()
    {
        WaitingWatcher watcher = new();
        await using WatchReader reader = new(watcher);

        await reader.NextAsync<DeviceEvent<TestDescriptor>.Snapshot>();
        Assert.IsTrue(reader.IsPending);

        await watcher.DisposeAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(reader.NextAsync);
    }

    [TestMethod]
    public async Task CallerTokenCancelsTheEnumeration()
    {
        using CancellationTokenSource cts = new();
        await using WatchReader reader = new(new WaitingWatcher(), cts.Token);

        await reader.NextAsync<DeviceEvent<TestDescriptor>.Snapshot>();
        Assert.IsTrue(reader.IsPending);

        await cts.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(reader.NextAsync);
    }

    [TestMethod]
    public async Task OnDisposedIsCalledOnce()
    {
        WaitingWatcher watcher = new();
        await watcher.DisposeAsync();
        await watcher.DisposeAsync();

        Assert.AreEqual(1, watcher.DisposedCount);
        Assert.ThrowsExactly<ObjectDisposedException>(() => watcher.WatchAsync(CancellationToken.None));
    }

    #endregion

    #region Watchers

    private sealed class WaitingWatcher : DeviceWatcher<TestDescriptor>
    {
        public int DisposedCount { get; private set; }

        protected override async IAsyncEnumerable<DeviceEvent<TestDescriptor>> WatchCoreAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            yield return new DeviceEvent<TestDescriptor>.Snapshot(ImmutableArray<TestDescriptor>.Empty);
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        protected override ValueTask OnDisposedAsync()
        {
            DisposedCount++;
            return ValueTask.CompletedTask;
        }
    }

    #endregion
}
