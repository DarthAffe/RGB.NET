using System;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.HID.Tests;

[TestClass]
public class DeviceChangeWatcherTest
{
    #region Constants

    private static readonly TimeSpan DEBOUNCE = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan FALLBACK = TimeSpan.FromSeconds(30);

    #endregion

    #region Properties & Fields

    private TestHidDeviceList _deviceList;
    private CountingTimeProvider _time;

    private ImmutableArray<TestDescriptor> _present;
    private int _enumerations;

    #endregion

    #region Setup

    [TestInitialize]
    public void Initialize()
    {
        _deviceList = new TestHidDeviceList();
        _time = new CountingTimeProvider();
        _present = [];
        _enumerations = 0;
    }

    #endregion

    #region Helper

    private DeviceChangeWatcherOptions Options => new() { Debounce = DEBOUNCE, TimeProvider = _time, DeviceList = _deviceList };

    private DeviceChangeWatcher<TestDescriptor> CreateWatcher(TimeSpan? fallbackInterval = null, Func<CancellationToken, ValueTask<ImmutableArray<TestDescriptor>>> enumerate = null)
        => new(enumerate ?? EnumerateAsync, fallbackInterval ?? Timeout.InfiniteTimeSpan, Options);

    // The watcher enumerates on its own thread, the present devices are set before it is signaled
    private ValueTask<ImmutableArray<TestDescriptor>> EnumerateAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _enumerations);
        return ValueTask.FromResult(_present);
    }

    private async Task WaitForTimersAsync(int count) => await TestTime.WaitUntilAsync(() => _time.Timers >= count);

    #endregion

    #region Tests

    [TestMethod]
    public async Task ReportsASnapshotRightAway()
    {
        _present = [new TestDescriptor("a"), new TestDescriptor("b")];
        await using WatchReader reader = new(CreateWatcher());

        CollectionAssert.AreEqual(new[] { "a", "b" }, await reader.NextSnapshotAsync());
        Assert.IsTrue(reader.IsPending);
        Assert.AreEqual(1, _enumerations);
    }

    [TestMethod]
    public async Task ReportsASnapshotAfterTheDeviceListStaysUnchangedForTheDebounce()
    {
        await using WatchReader reader = new(CreateWatcher());
        await reader.NextSnapshotAsync();
        Assert.IsTrue(reader.IsPending);

        _present = [new TestDescriptor("a")];
        _deviceList.RaiseChanged();
        await WaitForTimersAsync(1);

        _time.Advance(DEBOUNCE - TimeSpan.FromTicks(1));
        Assert.IsTrue(reader.IsPending);

        _time.Advance(TimeSpan.FromTicks(1));
        CollectionAssert.AreEqual(new[] { "a" }, await reader.NextSnapshotAsync());
        Assert.IsTrue(reader.IsPending);
    }

    [TestMethod]
    public async Task ChangesDuringTheDebounceRestartItAndGiveOneSnapshot()
    {
        await using WatchReader reader = new(CreateWatcher());
        await reader.NextSnapshotAsync();
        Assert.IsTrue(reader.IsPending);

        _deviceList.RaiseChanged();
        await WaitForTimersAsync(1);
        _time.Advance(DEBOUNCE - TimeSpan.FromTicks(1));

        _present = [new TestDescriptor("a")];
        _deviceList.RaiseChanged();
        await WaitForTimersAsync(2);
        _time.Advance(DEBOUNCE - TimeSpan.FromTicks(1));
        Assert.IsTrue(reader.IsPending);

        _time.Advance(TimeSpan.FromTicks(1));
        CollectionAssert.AreEqual(new[] { "a" }, await reader.NextSnapshotAsync());
        Assert.AreEqual(2, _enumerations);
        Assert.AreEqual(2, _time.Timers);
    }

    [TestMethod]
    public async Task ARequestDuringTheDebounceIsReportedRightAway()
    {
        DeviceChangeWatcher<TestDescriptor> watcher = CreateWatcher();
        await using WatchReader reader = new(watcher);
        await reader.NextSnapshotAsync();
        Assert.IsTrue(reader.IsPending);

        _deviceList.RaiseChanged();
        await WaitForTimersAsync(1);

        _present = [new TestDescriptor("a")];
        watcher.RequestSnapshot();
        CollectionAssert.AreEqual(new[] { "a" }, await reader.NextSnapshotAsync());

        // The change is still enumerated after the debounce
        Assert.IsTrue(reader.IsPending);
        await WaitForTimersAsync(2);
        _time.Advance(DEBOUNCE);
        await reader.NextSnapshotAsync();
        Assert.AreEqual(3, _enumerations);
    }

    [TestMethod]
    public async Task AChangeBehindARequestIsNotLost()
    {
        DeviceChangeWatcher<TestDescriptor> watcher = null;
        bool first = true;
        watcher = CreateWatcher(enumerate: cancellationToken =>
        {
            // Both are pending before the watcher waits for the next one
            if (first)
            {
                first = false;
                watcher.RequestSnapshot();
                _deviceList.RaiseChanged();
            }

            return EnumerateAsync(cancellationToken);
        });
        await using WatchReader reader = new(watcher);
        await reader.NextSnapshotAsync();

        // The request right away, the change after the debounce, since the SDK might not see the device yet
        await reader.NextSnapshotAsync();
        Assert.AreEqual(2, _enumerations);

        _present = [new TestDescriptor("a")];
        Assert.IsTrue(reader.IsPending);
        await WaitForTimersAsync(1);
        _time.Advance(DEBOUNCE);
        CollectionAssert.AreEqual(new[] { "a" }, await reader.NextSnapshotAsync());
        Assert.AreEqual(3, _enumerations);
    }

    [TestMethod]
    public async Task RequestedSnapshotsAreReportedRightAway()
    {
        DeviceChangeWatcher<TestDescriptor> watcher = CreateWatcher();
        await using WatchReader reader = new(watcher);
        await reader.NextSnapshotAsync();
        Assert.IsTrue(reader.IsPending);

        _present = [new TestDescriptor("a")];
        watcher.RequestSnapshot();

        CollectionAssert.AreEqual(new[] { "a" }, await reader.NextSnapshotAsync());
        Assert.AreEqual(0, _time.Timers);
    }

    [TestMethod]
    public async Task RequestsWhileNobodyWatchesAreDropped()
    {
        DeviceChangeWatcher<TestDescriptor> watcher = CreateWatcher();
        watcher.RequestSnapshot();

        await using WatchReader reader = new(watcher);
        await reader.NextSnapshotAsync();
        Assert.IsTrue(reader.IsPending);

        await Task.Delay(50);
        Assert.IsTrue(reader.IsPending);
        Assert.AreEqual(1, _enumerations);
    }

    [TestMethod]
    public async Task ChangesWhileEnumeratingAreNotLost()
    {
        bool first = true;
        await using WatchReader reader = new(CreateWatcher(enumerate: cancellationToken =>
        {
            if (first)
            {
                first = false;
                _deviceList.RaiseChanged();
            }

            return EnumerateAsync(cancellationToken);
        }));

        await reader.NextSnapshotAsync();
        Assert.IsTrue(reader.IsPending);

        await WaitForTimersAsync(1);
        _time.Advance(DEBOUNCE);
        await reader.NextSnapshotAsync();
        Assert.AreEqual(2, _enumerations);
    }

    [TestMethod]
    public async Task ReportsASnapshotAfterTheFallbackInterval()
    {
        await using WatchReader reader = new(CreateWatcher(FALLBACK));
        await reader.NextSnapshotAsync();
        Assert.IsTrue(reader.IsPending);
        await WaitForTimersAsync(1);

        _present = [new TestDescriptor("a")];
        _time.Advance(FALLBACK - TimeSpan.FromTicks(1));
        Assert.IsTrue(reader.IsPending);

        _time.Advance(TimeSpan.FromTicks(1));
        CollectionAssert.AreEqual(new[] { "a" }, await reader.NextSnapshotAsync());
        Assert.AreEqual(2, _enumerations);
    }

    [TestMethod]
    public async Task TheFallbackIntervalStartsOverAfterEverySnapshot()
    {
        DeviceChangeWatcher<TestDescriptor> watcher = CreateWatcher(FALLBACK);
        await using WatchReader reader = new(watcher);
        await reader.NextSnapshotAsync();
        Assert.IsTrue(reader.IsPending);
        await WaitForTimersAsync(1);

        _time.Advance(FALLBACK / 2);
        watcher.RequestSnapshot();
        await reader.NextSnapshotAsync();
        Assert.IsTrue(reader.IsPending);
        await WaitForTimersAsync(2);

        _time.Advance(FALLBACK / 2);
        await Task.Delay(50);
        Assert.IsTrue(reader.IsPending);

        _time.Advance(FALLBACK / 2);
        await reader.NextSnapshotAsync();
        Assert.AreEqual(3, _enumerations);
    }

    [TestMethod]
    public async Task AnInfiniteFallbackIntervalNeverEnumerates()
    {
        await using WatchReader reader = new(CreateWatcher(Timeout.InfiniteTimeSpan));
        await reader.NextSnapshotAsync();
        Assert.IsTrue(reader.IsPending);

        await Task.Delay(50);
        Assert.AreEqual(0, _time.Timers);
        Assert.IsTrue(reader.IsPending);
    }

    [TestMethod]
    public async Task EnumerationExceptionsEndTheEnumeration()
    {
        DeviceChangeWatcher<TestDescriptor> watcher = CreateWatcher(enumerate: cancellationToken => _enumerations == 1 ? throw new InvalidOperationException("SDK is gone.") : EnumerateAsync(cancellationToken));
        await using WatchReader reader = new(watcher);
        await reader.NextSnapshotAsync();

        watcher.RequestSnapshot();

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(reader.NextSnapshotAsync);
        Assert.AreEqual(0, _deviceList.SubscriberCount);
    }

    [TestMethod]
    public async Task CancellationEndsTheEnumerationAndUnsubscribes()
    {
        using CancellationTokenSource cts = new();
        await using WatchReader reader = new(CreateWatcher(FALLBACK), cts.Token);
        await reader.NextSnapshotAsync();
        Assert.IsTrue(reader.IsPending);
        Assert.AreEqual(1, _deviceList.SubscriberCount);

        await cts.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(reader.NextSnapshotAsync);
        Assert.AreEqual(0, _deviceList.SubscriberCount);
    }

    [TestMethod]
    public async Task DisposeEndsTheEnumerationAndUnsubscribes()
    {
        DeviceChangeWatcher<TestDescriptor> watcher = CreateWatcher();
        await using WatchReader reader = new(watcher);
        await reader.NextSnapshotAsync();
        Assert.IsTrue(reader.IsPending);

        await watcher.DisposeAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(reader.NextSnapshotAsync);
        Assert.AreEqual(0, _deviceList.SubscriberCount);
        Assert.ThrowsExactly<ObjectDisposedException>(() => watcher.WatchAsync(CancellationToken.None));
    }

    [TestMethod]
    public void TheArgumentsAreValidated()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DeviceChangeWatcher<TestDescriptor>(EnumerateAsync, TimeSpan.Zero));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DeviceChangeWatcher<TestDescriptor>(EnumerateAsync, TimeSpan.FromSeconds(-2)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DeviceChangeWatcher<TestDescriptor>(EnumerateAsync, FALLBACK, new DeviceChangeWatcherOptions { Debounce = TimeSpan.FromTicks(-1) }));
        Assert.ThrowsExactly<ArgumentNullException>(() => new DeviceChangeWatcher<TestDescriptor>(EnumerateAsync, FALLBACK, new DeviceChangeWatcherOptions { TimeProvider = null }));
        Assert.ThrowsExactly<ArgumentNullException>(() => new DeviceChangeWatcher<TestDescriptor>(null, FALLBACK));
    }

    #endregion
}
