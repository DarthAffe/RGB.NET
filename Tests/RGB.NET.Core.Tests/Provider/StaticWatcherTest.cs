using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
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
public class StaticWatcherTest
{
    #region Constants

    private static readonly TimeSpan INTERVAL = TimeSpan.FromSeconds(5);

    #endregion

    #region Tests

    [TestMethod]
    public async Task WithoutProbeReportsAllConfiguredAndCompletes()
    {
        ImmutableArray<TestDescriptor> configured = [new("a"), new("b")];
        await using WatchReader reader = new(new StaticWatcher<TestDescriptor>(configured));

        CollectionAssert.AreEqual(configured.ToArray(), (await reader.NextAsync<DeviceEvent<TestDescriptor>.Snapshot>()).Present.ToArray());
        Assert.IsTrue(await reader.CompletesAsync());
    }

    [TestMethod]
    public async Task SnapshotContainsOnlyReachableDevices()
    {
        TestDescriptor a = new("a");
        TestDescriptor b = new("b");
        Probe probe = new() { ["a"] = true, ["b"] = false };
        await using WatchReader reader = new(new StaticWatcher<TestDescriptor>([a, b], probe.Run, INTERVAL, new FakeTimeProvider()));

        CollectionAssert.AreEqual(new[] { a }, (await reader.NextAsync<DeviceEvent<TestDescriptor>.Snapshot>()).Present.ToArray());
        Assert.IsTrue(reader.IsPending);
    }

    [TestMethod]
    public async Task ReportsChangesAfterEveryInterval()
    {
        FakeTimeProvider time = new();
        TestDescriptor a = new("a");
        TestDescriptor b = new("b");
        Probe probe = new() { ["a"] = true, ["b"] = false };
        await using WatchReader reader = new(new StaticWatcher<TestDescriptor>([a, b], probe.Run, INTERVAL, time, missesUntilDeparted: 1));
        await reader.NextAsync();
        Assert.IsTrue(reader.IsPending);

        probe["a"] = false;
        probe["b"] = true;
        time.Advance(INTERVAL);

        Assert.AreEqual(a.Id, (await reader.NextAsync<DeviceEvent<TestDescriptor>.Departed>()).Id);
        Assert.AreSame(b, (await reader.NextAsync<DeviceEvent<TestDescriptor>.Arrived>()).Descriptor);

        // Unchanged results are not reported
        int calls = probe.Calls;
        await reader.AdvanceUntilAsync(time, INTERVAL, () => probe.Calls >= (calls + 4));

        probe["a"] = true;
        Assert.AreSame(a, (await reader.NextAsync<DeviceEvent<TestDescriptor>.Arrived>(time, INTERVAL)).Descriptor);
    }

    [TestMethod]
    public async Task ProbeExceptionCountsAsUnreachable()
    {
        FakeTimeProvider time = new();
        TestDescriptor a = new("a");
        bool fail = false;
        await using WatchReader reader = new(new StaticWatcher<TestDescriptor>([a], (_, _) => fail ? throw new InvalidOperationException("Timeout.") : ValueTask.FromResult(true), INTERVAL, time,
                                                                               missesUntilDeparted: 1));
        await reader.NextAsync();
        Assert.IsTrue(reader.IsPending);

        fail = true;
        time.Advance(INTERVAL);

        Assert.AreEqual(a.Id, (await reader.NextAsync<DeviceEvent<TestDescriptor>.Departed>()).Id);
    }

    [TestMethod]
    public async Task ADeviceDepartsAfterTheSetNumberOfFailedProbes()
    {
        FakeTimeProvider time = new();
        TestDescriptor a = new("a");
        Probe probe = new() { ["a"] = true };
        await using WatchReader reader = new(new StaticWatcher<TestDescriptor>([a], probe.Run, INTERVAL, time));
        await reader.NextAsync();

        // One failed probe is not enough
        probe["a"] = false;
        int calls = probe.Calls;
        await reader.AdvanceUntilAsync(time, INTERVAL, () => probe.Calls > calls);
        Assert.IsTrue(reader.IsPending);

        Assert.AreEqual(a.Id, (await reader.NextAsync<DeviceEvent<TestDescriptor>.Departed>(time, INTERVAL)).Id);
    }

    [TestMethod]
    public async Task TheFailedProbesOutliveAFreshSnapshot()
    {
        FakeTimeProvider time = new();
        TestDescriptor a = new("a");
        TestDescriptor b = new("b");
        Probe probe = new() { ["a"] = true, ["b"] = false };
        await using StaticWatcher<TestDescriptor> watcher = new([a, b], probe.Run, INTERVAL, time);

        CollectionAssert.AreEqual(new[] { a }, (await FirstSnapshotAsync()).ToArray());

        // A device that was reported stays in it, one that never passed does not show up
        probe["a"] = false;
        CollectionAssert.AreEqual(new[] { a }, (await FirstSnapshotAsync()).ToArray());
        Assert.IsEmpty(await FirstSnapshotAsync());

        async Task<ImmutableArray<TestDescriptor>> FirstSnapshotAsync()
        {
            await using IAsyncEnumerator<DeviceEvent<TestDescriptor>> enumerator = watcher.WatchAsync(CancellationToken.None).GetAsyncEnumerator();
            Assert.IsTrue(await enumerator.MoveNextAsync());
            return Assert.IsInstanceOfType<DeviceEvent<TestDescriptor>.Snapshot>(enumerator.Current).Present;
        }
    }

    [TestMethod]
    public void MissesUntilDepartedMustBePositive()
        => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new StaticWatcher<TestDescriptor>([], (_, _) => ValueTask.FromResult(true), INTERVAL, missesUntilDeparted: 0));

    [TestMethod]
    public async Task DisposeEndsTheEnumeration()
    {
        StaticWatcher<TestDescriptor> watcher = new([new TestDescriptor("a")], (_, _) => ValueTask.FromResult(true), INTERVAL, new FakeTimeProvider());
        await using WatchReader reader = new(watcher);
        await reader.NextAsync();
        Assert.IsTrue(reader.IsPending);

        await watcher.DisposeAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(reader.NextAsync);
        Assert.ThrowsExactly<ObjectDisposedException>(() => watcher.WatchAsync(CancellationToken.None));
    }

    [TestMethod]
    public void DefaultArrayThrows() => Assert.ThrowsExactly<ArgumentException>(() => new StaticWatcher<TestDescriptor>(default));

    #endregion

    private sealed class Probe : ConcurrentDictionary<string, bool>
    {
        private int _calls;
        public int Calls => Volatile.Read(ref _calls);

        public ValueTask<bool> Run(TestDescriptor descriptor, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            return ValueTask.FromResult(this[descriptor.Key]);
        }
    }
}
