using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Provider;
using RGB.NET.Core.Tests.TestDevices;

namespace RGB.NET.Core.Tests.Provider;

[TestClass]
public class EnumerateOnceWatcherTest
{
    #region Tests

    [TestMethod]
    public async Task ReportsOneSnapshotAndCompletes()
    {
        TestDescriptor device = new("a");
        await using WatchReader reader = new(new EnumerateOnceWatcher<TestDescriptor>(_ => ValueTask.FromResult<ImmutableArray<TestDescriptor>>([device])));

        DeviceEvent<TestDescriptor>.Snapshot snapshot = await reader.NextAsync<DeviceEvent<TestDescriptor>.Snapshot>();
        CollectionAssert.AreEqual(new[] { device }, snapshot.Present.ToArray());
        Assert.IsTrue(await reader.CompletesAsync());
    }

    [TestMethod]
    public async Task EnumeratesAgainForEveryEnumeration()
    {
        int count = 0;
        await using EnumerateOnceWatcher<TestDescriptor> watcher = new(_ =>
        {
            count++;
            return ValueTask.FromResult(ImmutableArray<TestDescriptor>.Empty);
        });

        for (int i = 0; i < 2; i++)
            await foreach (DeviceEvent<TestDescriptor> deviceEvent in watcher.WatchAsync(CancellationToken.None))
                Assert.IsInstanceOfType<DeviceEvent<TestDescriptor>.Snapshot>(deviceEvent);

        Assert.AreEqual(2, count);
    }

    [TestMethod]
    public async Task EnumerationExceptionEndsTheEnumeration()
    {
        await using WatchReader reader = new(new EnumerateOnceWatcher<TestDescriptor>(_ => throw new InvalidOperationException("SDK failed.")));

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(reader.NextAsync);
    }

    [TestMethod]
    public async Task WatchAfterDisposeThrows()
    {
        EnumerateOnceWatcher<TestDescriptor> watcher = new(_ => ValueTask.FromResult(ImmutableArray<TestDescriptor>.Empty));
        await watcher.DisposeAsync();
        await watcher.DisposeAsync();

        Assert.ThrowsExactly<ObjectDisposedException>(() => watcher.WatchAsync(CancellationToken.None));
    }

    #endregion
}
