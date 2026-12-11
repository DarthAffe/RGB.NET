using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HidSharp;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;

namespace RGB.NET.HID.Tests;

[TestClass]
public class HidDeviceDetectionTest
{
    #region Constants

    private const int VENDOR = 0x1234;
    private const int OTHER_VENDOR = 0x4321;
    private const int KEYBOARD = 0x0001;
    private const int UNKNOWN = 0x0100;

    private static readonly TimeSpan DEBOUNCE = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan RETRY = TimeSpan.FromSeconds(2);

    private static readonly HidDeviceDefinitions<string> DEFINITIONS = new([new HidDeviceDefinition<string>(VENDOR, KEYBOARD, RGBDeviceType.Keyboard, "Keyboard", "defined")]);

    #endregion

    #region Properties & Fields

    private TestHidDeviceList _deviceList;
    private CountingTimeProvider _time;

    private TestLogger _logger;
    private List<string> _calls;

    #endregion

    #region Setup

    [TestInitialize]
    public void Initialize()
    {
        _deviceList = new TestHidDeviceList();
        _time = new CountingTimeProvider();
        _logger = new TestLogger();
        _calls = [];
    }

    #endregion

    #region Helper

    // The key tells which definition every interface got
    private static IEnumerable<TestDescriptor> Describe(HidDevice device, HidDeviceDefinition<string> definition)
        => [new TestDescriptor($"{device.DevicePath}:{definition.ProviderData}:{definition.Model}")];

    private HidDeviceDefinition<string> FromLampArray(HidUnknownDevice device, HidLampArrayAttributes attributes)
    {
        _calls.Add($"lamparray {device.Device.DevicePath} {attributes.Kind}");
        return attributes.Kind == LampArrayKind.Peripheral ? null : new HidDeviceDefinition<string>(device.VendorId, device.ProductId, RGBDeviceType.Keyboard, device.ProductName ?? "?", $"lamparray-{attributes.Kind}");
    }

    private HidDeviceDefinition<string> FromProductId(HidUnknownDevice device)
    {
        _calls.Add($"productid {device.ProductId:X4}");
        return device.ProductId == UNKNOWN ? new HidDeviceDefinition<string>(device.VendorId, device.ProductId, RGBDeviceType.Mouse, device.ProductName ?? "?", "productid") : null;
    }

    private HidDeviceWatcherOptions<string> Options(HidDeviceDetection<string> detection, int[] undefinedVendorIds = null)
        => new() { Debounce = DEBOUNCE, TimeProvider = _time, Logger = _logger, Detection = detection, DeviceList = _deviceList, UndefinedVendorIds = undefinedVendorIds ?? [] };

    private HidDeviceWatcher<TestDescriptor, string> CreateWatcher(HidDetectionModes modes = HidDetectionModes.All)
        => new(DEFINITIONS, Describe, Options(new HidDeviceDetection<string>([VENDOR]) { Modes = modes, FromLampArray = FromLampArray, FromProductId = FromProductId }));

    private async Task<string[]> FirstSnapshotAsync(HidDetectionModes modes = HidDetectionModes.All)
    {
        await using WatchReader reader = new(CreateWatcher(modes));
        return await reader.NextSnapshotAsync();
    }

    private int LogCount(int eventId) => _logger.Entries.Count(x => x.EventId == eventId);

    private async Task<string[]> SnapshotAfterChangeAsync(WatchReader reader)
    {
        // The read has to wait for the change, otherwise the watcher does not start the debounce
        Assert.IsTrue(reader.IsPending);
        int timers = _time.Timers;
        _deviceList.RaiseChanged();
        await TestTime.WaitUntilAsync(() => _time.Timers > timers);
        _time.Advance(DEBOUNCE);

        return await reader.NextSnapshotAsync();
    }

    /// <param name="reader">The reader of the watcher.</param>
    /// <param name="retries">The retries since the last change, every one waits twice as long.</param>
    private async Task<string[]> SnapshotAfterRetryAsync(WatchReader reader, int retries = 0)
    {
        // Nothing changes, the retry interval passes
        int timers = _time.Timers;
        Assert.IsTrue(reader.IsPending);
        await TestTime.WaitUntilAsync(() => _time.Timers > timers);
        _time.Advance(RETRY * (1 << retries));

        return await reader.NextSnapshotAsync();
    }

    #endregion

    #region Tests

    [TestMethod]
    public async Task DefinedDevicesUseTheirDefinition()
    {
        _deviceList.Set(TestLampArray.Device(VENDOR, KEYBOARD, "a", LampArrayKind.Mouse));

        CollectionAssert.AreEqual(new[] { "a:defined:Keyboard" }, await FirstSnapshotAsync());
        Assert.IsEmpty(_calls);
    }

    [TestMethod]
    public async Task OnlyDevicesOfTheVendorsAreDetected()
    {
        _deviceList.Set(new TestHidDevice(OTHER_VENDOR, UNKNOWN, "a"));

        Assert.IsEmpty(await FirstSnapshotAsync());
        Assert.IsEmpty(_calls);
    }

    [TestMethod]
    public async Task TheLampArrayIsUsedFirst()
    {
        _deviceList.Set(TestLampArray.Device(VENDOR, UNKNOWN, "a", LampArrayKind.Keyboard, "Pad"));

        CollectionAssert.AreEqual(new[] { "a:lamparray-Keyboard:Pad" }, await FirstSnapshotAsync());
        CollectionAssert.AreEqual(new[] { "lamparray a Keyboard" }, _calls);
        Assert.AreEqual(1, LogCount(5001));
    }

    [TestMethod]
    public async Task TheProductIdDecidesIfTheLampArrayDoesntTellEnough()
    {
        _deviceList.Set(TestLampArray.Device(VENDOR, UNKNOWN, "a", LampArrayKind.Peripheral));

        CollectionAssert.AreEqual(new[] { "a:productid:Test" }, await FirstSnapshotAsync());
        CollectionAssert.AreEqual(new[] { "lamparray a Peripheral", "productid 0100" }, _calls);
    }

    [TestMethod]
    public async Task TheProductIdDecidesWithoutLampArray()
    {
        _deviceList.Set(new TestHidDevice(VENDOR, UNKNOWN, "a"));

        CollectionAssert.AreEqual(new[] { "a:productid:Test" }, await FirstSnapshotAsync());
        CollectionAssert.AreEqual(new[] { "productid 0100" }, _calls);
    }

    [TestMethod]
    public async Task AFailedLampArrayReadFallsBackToTheProductId()
    {
        // The descriptor has a LampArray, but the interface cannot be opened
        _deviceList.Set(new TestHidDevice(VENDOR, UNKNOWN, "a", reportDescriptor: TestLampArray.Descriptor));

        CollectionAssert.AreEqual(new[] { "a:productid:Test" }, await FirstSnapshotAsync());
        Assert.AreEqual(1, LogCount(5003));
    }

    [TestMethod]
    public async Task AFailedLampArrayReadIsDetectedAgainOnTheNextChange()
    {
        TestHidDevice device = TestLampArray.Device(VENDOR, UNKNOWN, "a", LampArrayKind.Keyboard);
        device.FailingOpens = 1;
        _deviceList.Set(device);
        await using WatchReader reader = new(CreateWatcher());

        // The product id stands in until the LampArray can be read
        CollectionAssert.AreEqual(new[] { "a:productid:Test" }, await reader.NextSnapshotAsync());
        CollectionAssert.AreEqual(new[] { "a:lamparray-Keyboard:Test" }, await SnapshotAfterChangeAsync(reader));
        CollectionAssert.AreEqual(new[] { "a:lamparray-Keyboard:Test" }, await SnapshotAfterChangeAsync(reader));

        CollectionAssert.AreEqual(new[] { "productid 0100", "lamparray a Keyboard" }, _calls);
        Assert.AreEqual(2, device.OpenCount);
        Assert.AreEqual(1, LogCount(5003));
    }

    [TestMethod]
    public async Task AFailedLampArrayReadIsDetectedAgainAfterTheRetryInterval()
    {
        TestHidDevice device = TestLampArray.Device(VENDOR, UNKNOWN, "a", LampArrayKind.Keyboard);
        device.FailingOpens = 1;
        _deviceList.Set(device);
        await using WatchReader reader = new(CreateWatcher());

        CollectionAssert.AreEqual(new[] { "a:productid:Test" }, await reader.NextSnapshotAsync());
        CollectionAssert.AreEqual(new[] { "a:lamparray-Keyboard:Test" }, await SnapshotAfterRetryAsync(reader));

        // Detected for good, nothing is tried again
        Assert.IsTrue(reader.IsPending);
        int timers = _time.Timers;
        _time.Advance(RETRY * 3);
        Assert.IsTrue(reader.IsPending);
        Assert.AreEqual(timers, _time.Timers);
        Assert.AreEqual(2, device.OpenCount);
    }

    [TestMethod]
    public async Task ALampArrayThatKeepsFailingIsLoggedOnce()
    {
        TestHidDevice device = TestLampArray.Device(VENDOR, UNKNOWN, "a", LampArrayKind.Keyboard);
        device.FailingOpens = 3;
        _deviceList.Set(device);
        await using WatchReader reader = new(CreateWatcher());

        CollectionAssert.AreEqual(new[] { "a:productid:Test" }, await reader.NextSnapshotAsync());
        CollectionAssert.AreEqual(new[] { "a:productid:Test" }, await SnapshotAfterRetryAsync(reader));
        CollectionAssert.AreEqual(new[] { "a:productid:Test" }, await SnapshotAfterRetryAsync(reader, 1));
        CollectionAssert.AreEqual(new[] { "a:lamparray-Keyboard:Test" }, await SnapshotAfterRetryAsync(reader, 2));

        Assert.AreEqual(4, device.OpenCount);
        Assert.AreEqual(1, LogCount(5003));
        // The product id while it stands in and the LampArray once it is read
        Assert.AreEqual(2, LogCount(5001));
    }

    [TestMethod]
    public async Task AFailedLampArrayReadWithoutProductIdRuleIsDetectedAgainOnTheNextChange()
    {
        TestHidDevice device = TestLampArray.Device(VENDOR, 0x0200, "a", LampArrayKind.Keyboard);
        device.FailingOpens = 1;
        _deviceList.Set(device);
        await using WatchReader reader = new(CreateWatcher());

        Assert.IsEmpty(await reader.NextSnapshotAsync());
        CollectionAssert.AreEqual(new[] { "a:lamparray-Keyboard:Test" }, await SnapshotAfterChangeAsync(reader));
    }

    [TestMethod]
    public async Task ADeviceNobodyDetectsIsntDetectedAgain()
    {
        TestHidDevice device = TestLampArray.Device(VENDOR, 0x0200, "a", LampArrayKind.Peripheral);
        _deviceList.Set(device);
        await using WatchReader reader = new(CreateWatcher());

        Assert.IsEmpty(await reader.NextSnapshotAsync());
        Assert.IsEmpty(await SnapshotAfterChangeAsync(reader));

        CollectionAssert.AreEqual(new[] { "lamparray a Peripheral", "productid 0200" }, _calls);
        Assert.AreEqual(1, device.OpenCount);
    }

    [TestMethod]
    public async Task AllInterfacesGetTheDefinitionOfTheLampArray()
    {
        _deviceList.Set(new TestHidDevice(VENDOR, UNKNOWN, "a"), TestLampArray.Device(VENDOR, UNKNOWN, "b", LampArrayKind.Speaker), new TestHidDevice(VENDOR, UNKNOWN, "c"));

        CollectionAssert.AreEqual(new[] { "a:lamparray-Speaker:Test", "b:lamparray-Speaker:Test", "c:lamparray-Speaker:Test" }, await FirstSnapshotAsync());
    }

    [TestMethod]
    public async Task TheNameComesFromTheFirstInterfaceThatAnswers()
    {
        _deviceList.Set(new TestHidDevice(VENDOR, UNKNOWN, "a", productName: null), new TestHidDevice(VENDOR, UNKNOWN, "b", productName: "  Mouse  "));

        CollectionAssert.AreEqual(new[] { "a:productid:Mouse", "b:productid:Mouse" }, await FirstSnapshotAsync());
    }

    [TestMethod]
    public async Task DevicesNobodyDetectsAreSkippedAndLogged()
    {
        _deviceList.Set(new TestHidDevice(VENDOR, 0x0200, "a"));

        Assert.IsEmpty(await FirstSnapshotAsync());
        Assert.AreEqual(1, LogCount(5002));
    }

    [TestMethod]
    public async Task ModesSwitchTheWaysOff()
    {
        _deviceList.Set(TestLampArray.Device(VENDOR, UNKNOWN, "a", LampArrayKind.Keyboard));

        Assert.IsEmpty(await FirstSnapshotAsync(HidDetectionModes.None));
        Assert.IsEmpty(_calls);

        CollectionAssert.AreEqual(new[] { "a:productid:Test" }, await FirstSnapshotAsync(HidDetectionModes.ProductId));
        CollectionAssert.AreEqual(new[] { "productid 0100" }, _calls);
    }

    [TestMethod]
    public async Task DevicesAreDetectedOncePerWatcher()
    {
        TestHidDevice device = TestLampArray.Device(VENDOR, UNKNOWN, "a", LampArrayKind.Keyboard);
        _deviceList.Set(device);
        await using WatchReader reader = new(CreateWatcher());
        await reader.NextSnapshotAsync();
        Assert.IsTrue(reader.IsPending);

        _deviceList.RaiseChanged();
        await TestTime.WaitUntilAsync(() => _time.Timers >= 1);
        _time.Advance(DEBOUNCE);

        CollectionAssert.AreEqual(new[] { "a:lamparray-Keyboard:Test" }, await reader.NextSnapshotAsync());
        Assert.HasCount(1, _calls);
        Assert.AreEqual(1, device.OpenCount);
        Assert.AreEqual(1, LogCount(5001));
    }

    [TestMethod]
    public async Task ADefinedDeviceWinsOverADetectedOneWithTheSameId()
    {
        List<string> described = [];
        _deviceList.Set(new TestHidDevice(VENDOR, UNKNOWN, "a"), new TestHidDevice(VENDOR, KEYBOARD, "b"));
        await using WatchReader reader = new(new HidDeviceWatcher<TestDescriptor, string>(DEFINITIONS, (_, definition) =>
                                                                                         {
                                                                                             described.Add(definition.ProviderData);
                                                                                             return [new TestDescriptor("same")];
                                                                                         },
                                                                                         Options(new HidDeviceDetection<string>([VENDOR]) { FromProductId = FromProductId })));

        CollectionAssert.AreEqual(new[] { "same" }, await reader.NextSnapshotAsync());
        CollectionAssert.AreEqual(new[] { "defined", "productid" }, described);
    }

    [TestMethod]
    public async Task VirtualDevicesAreNeverReported()
    {
        // Like the Dynamic Lighting device G HUB creates
        const string VIRTUAL = @"\\?\hid#hid_device_system_vhf#8&2992dd6c&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}";
        _deviceList.Set(TestLampArray.Device(VENDOR, 0x4099, VIRTUAL, LampArrayKind.Mouse, "HID VHF Driver"),
                        new TestHidDevice(VENDOR, KEYBOARD, VIRTUAL.ToUpperInvariant()),
                        new TestHidDevice(VENDOR, UNKNOWN, "a"));

        CollectionAssert.AreEqual(new[] { "a:productid:Test" }, await FirstSnapshotAsync());
        CollectionAssert.AreEqual(new[] { "productid 0100" }, _calls);
    }

    [TestMethod]
    public async Task ExceptionsOfTheProviderSkipTheDevice()
    {
        _deviceList.Set(new TestHidDevice(VENDOR, UNKNOWN, "a"));
        await using WatchReader reader = new(new HidDeviceWatcher<TestDescriptor, string>(DEFINITIONS, Describe,
                                                                                         Options(new HidDeviceDetection<string>([VENDOR]) { FromProductId = _ => throw new InvalidOperationException() })));

        Assert.IsEmpty(await reader.NextSnapshotAsync());
        Assert.AreEqual(1, LogCount(5004));
        Assert.AreEqual(LogLevel.Warning, _logger.Entries.Single(x => x.EventId == 5004).Level);
    }

    [TestMethod]
    public async Task AThrowingDetectionIsTriedAgainOnTheNextChange()
    {
        int calls = 0;
        _deviceList.Set(new TestHidDevice(VENDOR, UNKNOWN, "a"));
        await using WatchReader reader = new(new HidDeviceWatcher<TestDescriptor, string>(DEFINITIONS, Describe,
                                                                                         Options(new HidDeviceDetection<string>([VENDOR])
                                                                                         {
                                                                                             FromProductId = device => ++calls == 1 ? throw new InvalidOperationException() : FromProductId(device)
                                                                                         })));

        Assert.IsEmpty(await reader.NextSnapshotAsync());
        CollectionAssert.AreEqual(new[] { "a:productid:Test" }, await SnapshotAfterChangeAsync(reader));
        CollectionAssert.AreEqual(new[] { "a:productid:Test" }, await SnapshotAfterChangeAsync(reader));
        Assert.AreEqual(2, calls);
    }

    [TestMethod]
    public async Task AThrowingDetectionIsTriedAgainAfterTheRetryIntervalAndLoggedOnce()
    {
        int calls = 0;
        _deviceList.Set(new TestHidDevice(VENDOR, UNKNOWN, "a"));
        await using WatchReader reader = new(new HidDeviceWatcher<TestDescriptor, string>(DEFINITIONS, Describe,
                                                                                         Options(new HidDeviceDetection<string>([VENDOR])
                                                                                         {
                                                                                             FromProductId = device => ++calls <= 2 ? throw new InvalidOperationException() : FromProductId(device)
                                                                                         })));

        Assert.IsEmpty(await reader.NextSnapshotAsync());
        Assert.IsEmpty(await SnapshotAfterRetryAsync(reader));
        CollectionAssert.AreEqual(new[] { "a:productid:Test" }, await SnapshotAfterRetryAsync(reader, 1));
        Assert.AreEqual(3, calls);
        Assert.AreEqual(1, LogCount(5004));
    }

    [TestMethod]
    public async Task DetectedDevicesAreNotLoggedAsUndefined()
    {
        _deviceList.Set(new TestHidDevice(VENDOR, UNKNOWN, "a"), new TestHidDevice(VENDOR, 0x0200, "b"));
        await using WatchReader reader = new(new HidDeviceWatcher<TestDescriptor, string>(DEFINITIONS, Describe,
                                                                                         Options(new HidDeviceDetection<string>([VENDOR]) { FromProductId = FromProductId }, [VENDOR])));

        CollectionAssert.AreEqual(new[] { "a:productid:Test" }, await reader.NextSnapshotAsync());
        Assert.AreEqual(1, LogCount(5002));
        Assert.AreEqual(0, LogCount(5005));
    }

    #endregion
}
