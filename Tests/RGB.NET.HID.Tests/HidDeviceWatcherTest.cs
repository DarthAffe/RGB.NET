using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HidSharp;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.HID.Tests;

[TestClass]
public class HidDeviceWatcherTest
{
    #region Constants

    private const int VENDOR = 0x1234;
    private const int KEYBOARD = 0x0001;
    private const int MOUSE = 0x0002;
    private const int UNKNOWN = 0x0003;

    private static readonly TimeSpan DEBOUNCE = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan RETRY = TimeSpan.FromSeconds(2);

    private static readonly HidDeviceDefinitions<int> DEFINITIONS = new([
        new HidDeviceDefinition<int>(VENDOR, KEYBOARD, RGBDeviceType.Keyboard, "Keyboard", 1),
        new HidDeviceDefinition<int>(VENDOR, MOUSE, RGBDeviceType.Mouse, "Mouse", 2)
    ]);

    #endregion

    #region Properties & Fields

    private TestHidDeviceList _deviceList;
    private CountingTimeProvider _time;

    #endregion

    #region Setup

    [TestInitialize]
    public void Initialize()
    {
        _deviceList = new TestHidDeviceList();
        _time = new CountingTimeProvider();
    }

    #endregion

    #region Helper

    private static IEnumerable<TestDescriptor> DescribeByPath(HidDevice device, HidDeviceDefinition<int> definition) => [new TestDescriptor(device.DevicePath)];

    private HidDeviceWatcher<TestDescriptor, int> CreateWatcher(Func<HidDevice, HidDeviceDefinition<int>, IEnumerable<TestDescriptor>> describe = null, ILogger logger = null,
                                                                TimeSpan? retryInterval = null, int[] undefinedVendorIds = null)
        => new(DEFINITIONS, describe ?? DescribeByPath, new HidDeviceWatcherOptions<int>
                                                        {
                                                            Debounce = DEBOUNCE,
                                                            TimeProvider = _time,
                                                            Logger = logger ?? new TestLogger(),
                                                            DescribeRetryInterval = retryInterval ?? RETRY,
                                                            DeviceList = _deviceList,
                                                            UndefinedVendorIds = undefinedVendorIds ?? []
                                                        });

    private async Task WaitForTimersAsync(int count) => await TestTime.WaitUntilAsync(() => _time.Timers >= count);

    // The watcher describes on its own thread, the counts are read after the snapshot it is part of
    private static Func<HidDevice, HidDeviceDefinition<int>, IEnumerable<TestDescriptor>> CountDescribes(Dictionary<string, int> describes)
        => (device, definition) =>
        {
            describes[device.DevicePath] = describes.GetValueOrDefault(device.DevicePath) + 1;
            return DescribeByPath(device, definition);
        };

    /// <summary>
    /// Raises a change of the device list and lets the debounce pass.
    /// </summary>
    /// <param name="reader">The reader, the watcher only waits for the change once it is asked for the next event.</param>
    /// <param name="timers">The number of debounce timers started including this one.</param>
    private async Task ChangeAsync(WatchReader reader, int timers)
    {
        Assert.IsTrue(reader.IsPending);
        _deviceList.RaiseChanged();
        await WaitForTimersAsync(timers);
        _time.Advance(DEBOUNCE);
    }

    #endregion

    #region Tests

    [TestMethod]
    public async Task ReportsTheDefinedDevicesRightAway()
    {
        _deviceList.Set(new TestHidDevice(VENDOR, KEYBOARD, "a"), new TestHidDevice(VENDOR, UNKNOWN, "b"), new TestHidDevice(0x4321, KEYBOARD, "c"), new TestHidDevice(VENDOR, MOUSE, "d"));
        await using WatchReader reader = new(CreateWatcher());

        CollectionAssert.AreEqual(new[] { "a", "d" }, await reader.NextSnapshotAsync());
        Assert.IsTrue(reader.IsPending);
    }

    [TestMethod]
    public async Task DescribeGetsTheMatchingDefinition()
    {
        _deviceList.Set(new TestHidDevice(VENDOR, KEYBOARD, "a"), new TestHidDevice(VENDOR, MOUSE, "b"));
        await using WatchReader reader = new(CreateWatcher((device, definition) => [new TestDescriptor($"{device.DevicePath}-{definition.Model}-{definition.ProviderData}")]));

        CollectionAssert.AreEqual(new[] { "a-Keyboard-1", "b-Mouse-2" }, await reader.NextSnapshotAsync());
    }

    [TestMethod]
    public async Task DescribeCanReportNoneOrMultipleDescriptors()
    {
        _deviceList.Set(new TestHidDevice(VENDOR, KEYBOARD, "a"), new TestHidDevice(VENDOR, MOUSE, "b"));
        await using WatchReader reader = new(CreateWatcher((device, definition) => definition.ProductId == KEYBOARD ? [] : [new TestDescriptor("b/ch1"), new TestDescriptor("b/ch2")]));

        CollectionAssert.AreEqual(new[] { "b/ch1", "b/ch2" }, await reader.NextSnapshotAsync());
    }

    [TestMethod]
    public async Task InterfacesOfTheSameDeviceAreReportedOnce()
    {
        _deviceList.Set(new TestHidDevice(VENDOR, KEYBOARD, "if0"), new TestHidDevice(VENDOR, KEYBOARD, "if1"), new TestHidDevice(VENDOR, MOUSE, "mouse"));
        await using WatchReader reader = new(CreateWatcher((device, definition) => [new TestDescriptor(definition.Model)]));

        CollectionAssert.AreEqual(new[] { "Keyboard", "Mouse" }, await reader.NextSnapshotAsync());
    }

    [TestMethod]
    public async Task ReportsASnapshotAfterTheListStaysUnchangedForTheDebounce()
    {
        await using WatchReader reader = new(CreateWatcher());
        CollectionAssert.AreEqual(Array.Empty<string>(), await reader.NextSnapshotAsync());
        Assert.IsTrue(reader.IsPending);

        _deviceList.Set(new TestHidDevice(VENDOR, KEYBOARD, "a"));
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

        _deviceList.Set(new TestHidDevice(VENDOR, KEYBOARD, "a"));
        _deviceList.RaiseChanged();
        await WaitForTimersAsync(1);
        _time.Advance(DEBOUNCE - TimeSpan.FromTicks(1));

        _deviceList.Set(new TestHidDevice(VENDOR, KEYBOARD, "a"), new TestHidDevice(VENDOR, MOUSE, "b"));
        _deviceList.RaiseChanged();
        _deviceList.RaiseChanged();
        _time.Advance(TimeSpan.FromTicks(1));
        await WaitForTimersAsync(2);
        Assert.IsTrue(reader.IsPending);

        _time.Advance(DEBOUNCE);
        CollectionAssert.AreEqual(new[] { "a", "b" }, await reader.NextSnapshotAsync());
        Assert.IsTrue(reader.IsPending);
        Assert.AreEqual(2, _time.Timers);
    }

    [TestMethod]
    public async Task ChangesWhileDescribingAreNotLost()
    {
        _deviceList.Set(new TestHidDevice(VENDOR, KEYBOARD, "a"));
        bool first = true;
        await using WatchReader reader = new(CreateWatcher((device, definition) =>
        {
            if (first)
            {
                first = false;
                _deviceList.Set(new TestHidDevice(VENDOR, KEYBOARD, "a"), new TestHidDevice(VENDOR, MOUSE, "b"));
                _deviceList.RaiseChanged();
            }

            return DescribeByPath(device, definition);
        }));

        CollectionAssert.AreEqual(new[] { "a" }, await reader.NextSnapshotAsync());
        Assert.IsTrue(reader.IsPending);

        await WaitForTimersAsync(1);
        _time.Advance(DEBOUNCE);
        CollectionAssert.AreEqual(new[] { "a", "b" }, await reader.NextSnapshotAsync());
    }

    [TestMethod]
    public async Task DescribeExceptionsSkipTheDeviceAndAreLogged()
    {
        TestLogger logger = new();
        _deviceList.Set(new TestHidDevice(VENDOR, KEYBOARD, "gone"), new TestHidDevice(VENDOR, MOUSE, "b"));
        await using WatchReader reader = new(CreateWatcher((device, definition) => device.DevicePath == "gone" ? throw new InvalidOperationException("Device is gone.") : DescribeByPath(device, definition), logger));

        CollectionAssert.AreEqual(new[] { "b" }, await reader.NextSnapshotAsync());
        Assert.IsTrue(reader.IsPending);

        (int eventId, LogLevel level, _, Exception exception) = logger.Entries.Single();
        Assert.AreEqual(5000, eventId);
        Assert.AreEqual(LogLevel.Warning, level);
        Assert.IsInstanceOfType<InvalidOperationException>(exception);
    }

    [TestMethod]
    public async Task ConnectedDevicesAreDescribedOnce()
    {
        Dictionary<string, int> describes = [];
        _deviceList.Set(new TestHidDevice(VENDOR, KEYBOARD, "a"), new TestHidDevice(VENDOR, MOUSE, "b"));
        await using WatchReader reader = new(CreateWatcher(CountDescribes(describes)));
        CollectionAssert.AreEqual(new[] { "a", "b" }, await reader.NextSnapshotAsync());

        _deviceList.Set(new TestHidDevice(VENDOR, KEYBOARD, "a"), new TestHidDevice(VENDOR, MOUSE, "b"), new TestHidDevice(VENDOR, MOUSE, "c"));
        await ChangeAsync(reader, 1);
        CollectionAssert.AreEqual(new[] { "a", "b", "c" }, await reader.NextSnapshotAsync());

        await ChangeAsync(reader, 2);
        CollectionAssert.AreEqual(new[] { "a", "b", "c" }, await reader.NextSnapshotAsync());

        Assert.AreEqual(1, describes["a"]);
        Assert.AreEqual(1, describes["b"]);
        Assert.AreEqual(1, describes["c"]);
    }

    [TestMethod]
    public async Task DevicesPluggedInAgainAreDescribedAgain()
    {
        Dictionary<string, int> describes = [];
        _deviceList.Set(new TestHidDevice(VENDOR, KEYBOARD, "a"), new TestHidDevice(VENDOR, MOUSE, "b"));
        await using WatchReader reader = new(CreateWatcher(CountDescribes(describes)));
        await reader.NextSnapshotAsync();

        _deviceList.Set(new TestHidDevice(VENDOR, MOUSE, "b"));
        await ChangeAsync(reader, 1);
        CollectionAssert.AreEqual(new[] { "b" }, await reader.NextSnapshotAsync());

        _deviceList.Set(new TestHidDevice(VENDOR, KEYBOARD, "a"), new TestHidDevice(VENDOR, MOUSE, "b"));
        await ChangeAsync(reader, 2);
        CollectionAssert.AreEqual(new[] { "a", "b" }, await reader.NextSnapshotAsync());

        Assert.AreEqual(2, describes["a"]);
        Assert.AreEqual(1, describes["b"]);
    }

    [TestMethod]
    public async Task FailedDescribesAreTriedAgainOnTheNextChange()
    {
        int describes = 0;
        _deviceList.Set(new TestHidDevice(VENDOR, KEYBOARD, "a"));
        await using WatchReader reader = new(CreateWatcher((device, definition) => ++describes == 1 ? throw new InvalidOperationException("Device is busy.") : DescribeByPath(device, definition)));
        CollectionAssert.AreEqual(Array.Empty<string>(), await reader.NextSnapshotAsync());

        // The first timer waits for the retry
        await ChangeAsync(reader, 2);
        CollectionAssert.AreEqual(new[] { "a" }, await reader.NextSnapshotAsync());

        await ChangeAsync(reader, 3);
        CollectionAssert.AreEqual(new[] { "a" }, await reader.NextSnapshotAsync());

        Assert.AreEqual(2, describes);
    }

    [TestMethod]
    public async Task FailedDescribesAreTriedAgainAfterTheRetryInterval()
    {
        int describes = 0;
        _deviceList.Set(new TestHidDevice(VENDOR, KEYBOARD, "a"));
        await using WatchReader reader = new(CreateWatcher((device, definition) => ++describes == 1 ? throw new InvalidOperationException("Device is busy.") : DescribeByPath(device, definition)));
        CollectionAssert.AreEqual(Array.Empty<string>(), await reader.NextSnapshotAsync());

        Assert.IsTrue(reader.IsPending);
        await WaitForTimersAsync(1);
        _time.Advance(RETRY - TimeSpan.FromTicks(1));
        Assert.IsTrue(reader.IsPending);

        _time.Advance(TimeSpan.FromTicks(1));
        CollectionAssert.AreEqual(new[] { "a" }, await reader.NextSnapshotAsync());

        // Nothing failed, so nothing is tried again
        Assert.IsTrue(reader.IsPending);
        _time.Advance(RETRY * 3);
        Assert.IsTrue(reader.IsPending);
        Assert.AreEqual(1, _time.Timers);
        Assert.AreEqual(2, describes);
    }

    [TestMethod]
    public async Task ADescribeThatKeepsFailingIsLoggedOnce()
    {
        TestLogger logger = new();
        int describes = 0;
        _deviceList.Set(new TestHidDevice(VENDOR, KEYBOARD, "a"), new TestHidDevice(VENDOR, MOUSE, "b"));
        await using WatchReader reader = new(CreateWatcher((device, definition) => device.DevicePath == "a" && (++describes <= 3) ? throw new InvalidOperationException("Device is busy.") : DescribeByPath(device, definition), logger));
        CollectionAssert.AreEqual(new[] { "b" }, await reader.NextSnapshotAsync());

        for (int i = 1; i <= 2; i++)
        {
            Assert.IsTrue(reader.IsPending);
            await WaitForTimersAsync(i);
            _time.Advance(RETRY * (1 << (i - 1)));
            CollectionAssert.AreEqual(new[] { "b" }, await reader.NextSnapshotAsync());
        }

        Assert.IsTrue(reader.IsPending);
        await WaitForTimersAsync(3);
        _time.Advance(RETRY * 4);
        CollectionAssert.AreEqual(new[] { "a", "b" }, await reader.NextSnapshotAsync());

        Assert.AreEqual(4, describes);
        Assert.AreEqual(1, logger.Entries.Count(x => x.EventId == 5000));
    }

    [TestMethod]
    public async Task EveryRetryWaitsTwiceAsLongUntilTheListChanges()
    {
        TimeSpan max = TimeSpan.FromMinutes(5);
        int describes = 0;
        _deviceList.Set(new TestHidDevice(VENDOR, KEYBOARD, "a"));
        await using WatchReader reader = new(CreateWatcher((_, _) =>
        {
            describes++;
            throw new UnauthorizedAccessException("No access to the device.");
        }));
        await reader.NextSnapshotAsync();

        // 2, 4, 8 ... 256 seconds, then 5 minutes
        TimeSpan delay = RETRY;
        for (int i = 1; i <= 10; i++)
        {
            Assert.IsTrue(reader.IsPending);
            await WaitForTimersAsync(i);
            _time.Advance((delay < max ? delay : max) - TimeSpan.FromTicks(1));
            await Task.Delay(20);
            Assert.IsTrue(reader.IsPending);
            Assert.AreEqual(i, describes);

            _time.Advance(TimeSpan.FromTicks(1));
            await reader.NextSnapshotAsync();
            delay *= 2;
        }

        Assert.AreEqual(11, describes);

        // A change starts over with the retry interval
        await ChangeAsync(reader, 12);
        await reader.NextSnapshotAsync();

        Assert.IsTrue(reader.IsPending);
        await WaitForTimersAsync(13);
        _time.Advance(RETRY);
        await reader.NextSnapshotAsync();
        Assert.AreEqual(13, describes);
    }

    [TestMethod]
    public async Task AnInfiniteRetryIntervalOnlyTriesAgainOnTheNextChange()
    {
        int describes = 0;
        _deviceList.Set(new TestHidDevice(VENDOR, KEYBOARD, "a"));
        await using WatchReader reader = new(CreateWatcher((device, definition) => ++describes == 1 ? throw new InvalidOperationException("Device is busy.") : DescribeByPath(device, definition),
                                                           retryInterval: Timeout.InfiniteTimeSpan));
        CollectionAssert.AreEqual(Array.Empty<string>(), await reader.NextSnapshotAsync());

        Assert.IsTrue(reader.IsPending);
        _time.Advance(TimeSpan.FromHours(1));
        Assert.IsTrue(reader.IsPending);
        Assert.AreEqual(0, _time.Timers);

        await ChangeAsync(reader, 1);
        CollectionAssert.AreEqual(new[] { "a" }, await reader.NextSnapshotAsync());
    }

    [TestMethod]
    public async Task UndefinedDevicesOfTheVendorsAreLoggedOnce()
    {
        TestLogger logger = new();
        _deviceList.Set(new TestHidDevice(VENDOR, KEYBOARD, "a"), new TestHidDevice(VENDOR, UNKNOWN, "b0", "Pad"), new TestHidDevice(VENDOR, UNKNOWN, "b1", "Pad"),
                        new TestHidDevice(0x4321, UNKNOWN, "c"));
        await using WatchReader reader = new(CreateWatcher(logger: logger, undefinedVendorIds: [VENDOR]));
        CollectionAssert.AreEqual(new[] { "a" }, await reader.NextSnapshotAsync());

        await ChangeAsync(reader, 1);
        CollectionAssert.AreEqual(new[] { "a" }, await reader.NextSnapshotAsync());

        (int eventId, LogLevel level, _, _) = logger.Entries.Single();
        Assert.AreEqual(5005, eventId);
        Assert.AreEqual(LogLevel.Information, level);
    }

    [TestMethod]
    public async Task WatchingAgainDescribesEveryDeviceAgain()
    {
        Dictionary<string, int> describes = [];
        HidDeviceWatcher<TestDescriptor, int> watcher = CreateWatcher(CountDescribes(describes));
        _deviceList.Set(new TestHidDevice(VENDOR, KEYBOARD, "a"));

        using (CancellationTokenSource cts = new())
        {
            IAsyncEnumerator<DeviceEvent<TestDescriptor>> enumerator = watcher.WatchAsync(cts.Token).GetAsyncEnumerator();
            Assert.IsTrue(await enumerator.MoveNextAsync());
            await enumerator.DisposeAsync();
        }

        await using WatchReader reader = new(watcher);
        CollectionAssert.AreEqual(new[] { "a" }, await reader.NextSnapshotAsync());

        Assert.AreEqual(2, describes["a"]);
    }

    [TestMethod]
    public async Task CancellationEndsTheEnumerationAndUnsubscribes()
    {
        using CancellationTokenSource cts = new();
        await using WatchReader reader = new(CreateWatcher(), cts.Token);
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
        HidDeviceWatcher<TestDescriptor, int> watcher = CreateWatcher();
        await using WatchReader reader = new(watcher);
        await reader.NextSnapshotAsync();
        Assert.IsTrue(reader.IsPending);

        await watcher.DisposeAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(reader.NextSnapshotAsync);
        Assert.AreEqual(0, _deviceList.SubscriberCount);
        Assert.ThrowsExactly<ObjectDisposedException>(() => watcher.WatchAsync(CancellationToken.None));
    }

    [TestMethod]
    public async Task WatchingAgainStartsWithAFreshSnapshot()
    {
        HidDeviceWatcher<TestDescriptor, int> watcher = CreateWatcher();
        _deviceList.Set(new TestHidDevice(VENDOR, KEYBOARD, "a"));

        using (CancellationTokenSource cts = new())
        {
            IAsyncEnumerator<DeviceEvent<TestDescriptor>> enumerator = watcher.WatchAsync(cts.Token).GetAsyncEnumerator();
            Assert.IsTrue(await enumerator.MoveNextAsync());
            await enumerator.DisposeAsync();
        }

        Assert.AreEqual(0, _deviceList.SubscriberCount);

        _deviceList.Set(new TestHidDevice(VENDOR, KEYBOARD, "a"), new TestHidDevice(VENDOR, MOUSE, "b"));
        await using WatchReader reader = new(watcher);
        CollectionAssert.AreEqual(new[] { "a", "b" }, await reader.NextSnapshotAsync());
    }

    [TestMethod]
    public void TheOptionsAreValidated()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new HidDeviceWatcher<TestDescriptor, int>(DEFINITIONS, DescribeByPath, new HidDeviceWatcherOptions<int> { Debounce = TimeSpan.FromTicks(-1) }));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new HidDeviceWatcher<TestDescriptor, int>(DEFINITIONS, DescribeByPath, new HidDeviceWatcherOptions<int> { DescribeRetryInterval = TimeSpan.Zero }));
        Assert.ThrowsExactly<ArgumentNullException>(() => new HidDeviceWatcher<TestDescriptor, int>(DEFINITIONS, DescribeByPath, new HidDeviceWatcherOptions<int> { Logger = null }));
        Assert.ThrowsExactly<ArgumentNullException>(() => new HidDeviceWatcher<TestDescriptor, int>(DEFINITIONS, DescribeByPath, new HidDeviceWatcherOptions<int> { UndefinedVendorIds = null }));
    }

    #endregion
}
