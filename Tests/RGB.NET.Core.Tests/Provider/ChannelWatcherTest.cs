using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Provider;
using RGB.NET.Core.Tests.TestDevices;

namespace RGB.NET.Core.Tests.Provider;

[TestClass]
public class ChannelWatcherTest
{
    #region Tests

    [TestMethod]
    public async Task ReportsASnapshotAndThePushedChanges()
    {
        TestDescriptor a = new("a");
        TestDescriptor b = new("b");
        ChannelWatcher<TestDescriptor> watcher = new(_ => ValueTask.FromResult<ImmutableArray<TestDescriptor>>([a]));
        await using WatchReader reader = new(watcher);

        CollectionAssert.AreEqual(new[] { a }, (await reader.NextAsync<DeviceEvent<TestDescriptor>.Snapshot>()).Present.ToArray());

        watcher.Arrive(b);
        watcher.Depart(a.Id);

        Assert.AreSame(b, (await reader.NextAsync<DeviceEvent<TestDescriptor>.Arrived>()).Descriptor);
        Assert.AreEqual(a.Id, (await reader.NextAsync<DeviceEvent<TestDescriptor>.Departed>()).Id);
        Assert.IsTrue(reader.IsPending);
    }

    [TestMethod]
    public async Task RequestSnapshotEnumeratesAgain()
    {
        ImmutableArray<TestDescriptor> present = [new("a")];
        ChannelWatcher<TestDescriptor> watcher = new(_ => ValueTask.FromResult(present));
        await using WatchReader reader = new(watcher);
        await reader.NextAsync();

        present = [new("a"), new("b")];
        watcher.RequestSnapshot();

        CollectionAssert.AreEqual(present.ToArray(), (await reader.NextAsync<DeviceEvent<TestDescriptor>.Snapshot>()).Present.ToArray());
    }

    [TestMethod]
    public async Task ChangesWhileNotWatchedAreDropped()
    {
        ChannelWatcher<TestDescriptor> watcher = new(_ => ValueTask.FromResult(ImmutableArray<TestDescriptor>.Empty));
        watcher.Arrive(new TestDescriptor("a"));
        watcher.RequestSnapshot();

        await using WatchReader reader = new(watcher);
        await reader.NextAsync<DeviceEvent<TestDescriptor>.Snapshot>();

        Assert.IsTrue(reader.IsPending);
    }

    [TestMethod]
    public async Task ChangesDuringTheEnumerationAreKept()
    {
        TestDescriptor a = new("a");
        ChannelWatcher<TestDescriptor> watcher = null;
        watcher = new ChannelWatcher<TestDescriptor>(_ =>
        {
            watcher!.Arrive(a);
            return ValueTask.FromResult(ImmutableArray<TestDescriptor>.Empty);
        });
        await using WatchReader reader = new(watcher);

        await reader.NextAsync<DeviceEvent<TestDescriptor>.Snapshot>();
        Assert.AreSame(a, (await reader.NextAsync<DeviceEvent<TestDescriptor>.Arrived>()).Descriptor);
    }

    [TestMethod]
    public async Task NewEnumerationEndsThePreviousOne()
    {
        TestDescriptor a = new("a");
        ChannelWatcher<TestDescriptor> watcher = new(_ => ValueTask.FromResult(ImmutableArray<TestDescriptor>.Empty));
        await using WatchReader first = new(watcher);
        await first.NextAsync();
        Assert.IsTrue(first.IsPending);

        IAsyncEnumerator<DeviceEvent<TestDescriptor>> second = watcher.WatchAsync(CancellationToken.None).GetAsyncEnumerator();
        Assert.IsTrue(await second.MoveNextAsync());
        Assert.IsTrue(await first.CompletesAsync());

        watcher.Arrive(a);
        Assert.IsTrue(await second.MoveNextAsync());
        Assert.AreSame(a, Assert.IsInstanceOfType<DeviceEvent<TestDescriptor>.Arrived>(second.Current).Descriptor);
        await second.DisposeAsync();
    }

    [TestMethod]
    public async Task DisposeEndsTheEnumeration()
    {
        ChannelWatcher<TestDescriptor> watcher = new(_ => ValueTask.FromResult(ImmutableArray<TestDescriptor>.Empty));
        await using WatchReader reader = new(watcher);
        await reader.NextAsync();
        Assert.IsTrue(reader.IsPending);

        await watcher.DisposeAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(reader.NextAsync);
        Assert.ThrowsExactly<ObjectDisposedException>(() => watcher.WatchAsync(CancellationToken.None));
        watcher.Arrive(new TestDescriptor("a"));
    }

    #endregion
}
