using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Provider;
using RGB.NET.Core.Tests.TestDevices;

namespace RGB.NET.Core.Tests.Provider;

[TestClass]
public class PollingWatcherTest
{
    #region Constants

    private static readonly TimeSpan INTERVAL = TimeSpan.FromSeconds(2);

    #endregion

    #region Tests

    [TestMethod]
    public async Task ReportsASnapshotRightAwayAndAfterEveryInterval()
    {
        FakeTimeProvider time = new();
        ImmutableArray<TestDescriptor> present = [new("a")];
        await using WatchReader reader = new(new PollingWatcher<TestDescriptor>(_ => ValueTask.FromResult(present), INTERVAL, time));

        CollectionAssert.AreEqual(present.ToArray(), (await reader.NextAsync<DeviceEvent<TestDescriptor>.Snapshot>()).Present.ToArray());
        Assert.IsTrue(reader.IsPending);

        present = [new("a"), new("b")];
        time.Advance(INTERVAL - TimeSpan.FromTicks(1));
        Assert.IsTrue(reader.IsPending);

        time.Advance(TimeSpan.FromTicks(1));
        CollectionAssert.AreEqual(present.ToArray(), (await reader.NextAsync<DeviceEvent<TestDescriptor>.Snapshot>()).Present.ToArray());
    }

    [TestMethod]
    public async Task CancellationEndsTheEnumeration()
    {
        using CancellationTokenSource cts = new();
        await using WatchReader reader = new(new PollingWatcher<TestDescriptor>(_ => ValueTask.FromResult(ImmutableArray<TestDescriptor>.Empty), INTERVAL, new FakeTimeProvider()), cts.Token);
        await reader.NextAsync();
        Assert.IsTrue(reader.IsPending);

        await cts.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(reader.NextAsync);
    }

    [TestMethod]
    public async Task DisposeEndsTheEnumeration()
    {
        PollingWatcher<TestDescriptor> watcher = new(_ => ValueTask.FromResult(ImmutableArray<TestDescriptor>.Empty), INTERVAL, new FakeTimeProvider());
        await using WatchReader reader = new(watcher);
        await reader.NextAsync();
        Assert.IsTrue(reader.IsPending);

        await watcher.DisposeAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(reader.NextAsync);
        Assert.ThrowsExactly<ObjectDisposedException>(() => watcher.WatchAsync(CancellationToken.None));
    }

    [TestMethod]
    public async Task EnumerationExceptionEndsTheEnumeration()
    {
        FakeTimeProvider time = new();
        bool fail = false;
        await using WatchReader reader = new(new PollingWatcher<TestDescriptor>(_ => fail ? throw new InvalidOperationException("SDK failed.") : ValueTask.FromResult(ImmutableArray<TestDescriptor>.Empty), INTERVAL, time));
        await reader.NextAsync();
        Assert.IsTrue(reader.IsPending);

        fail = true;
        time.Advance(INTERVAL);

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(reader.NextAsync);
    }

    [TestMethod]
    public async Task ADeviceIsKeptUntilItWasMissingForTheSetNumberOfPolls()
    {
        FakeTimeProvider time = new();
        TestDescriptor a = new("a");
        TestDescriptor b = new("b");
        ImmutableArray<TestDescriptor> present = [a, b];
        PollingWatcher<TestDescriptor> watcher = new(_ => ValueTask.FromResult(present), INTERVAL, time, 3);
        await using WatchReader reader = new(watcher);
        await reader.NextAsync();

        present = [b];
        CollectionAssert.AreEquivalent(new[] { a, b }, (await reader.NextAsync<DeviceEvent<TestDescriptor>.Snapshot>(time, INTERVAL)).Present.ToArray());
        CollectionAssert.AreEquivalent(new[] { a, b }, (await reader.NextAsync<DeviceEvent<TestDescriptor>.Snapshot>(time, INTERVAL)).Present.ToArray());
        CollectionAssert.AreEqual(new[] { b }, (await reader.NextAsync<DeviceEvent<TestDescriptor>.Snapshot>(time, INTERVAL)).Present.ToArray());
    }

    [TestMethod]
    public async Task AFoundDeviceStartsCountingAgain()
    {
        FakeTimeProvider time = new();
        TestDescriptor a = new("a");
        ImmutableArray<TestDescriptor> present = [a];
        await using WatchReader reader = new(new PollingWatcher<TestDescriptor>(_ => ValueTask.FromResult(present), INTERVAL, time));
        await reader.NextAsync();

        foreach (ImmutableArray<TestDescriptor> next in (ImmutableArray<TestDescriptor>[])[[], [a], []])
        {
            present = next;
            CollectionAssert.AreEqual(new[] { a }, (await reader.NextAsync<DeviceEvent<TestDescriptor>.Snapshot>(time, INTERVAL)).Present.ToArray());
        }

        Assert.IsEmpty((await reader.NextAsync<DeviceEvent<TestDescriptor>.Snapshot>(time, INTERVAL)).Present);
    }

    [TestMethod]
    public void MissesUntilDepartedMustBePositive()
        => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PollingWatcher<TestDescriptor>(_ => ValueTask.FromResult(ImmutableArray<TestDescriptor>.Empty), INTERVAL, missesUntilDeparted: 0));

    [TestMethod]
    public void IntervalMustBePositive()
        => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PollingWatcher<TestDescriptor>(_ => ValueTask.FromResult(ImmutableArray<TestDescriptor>.Empty), TimeSpan.Zero));

    #endregion
}
