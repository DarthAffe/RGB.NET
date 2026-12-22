using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.PlayStation;

namespace RGB.NET.Devices.Tests.PlayStation;

[TestClass]
public class PlayStationDeviceProviderTest
{
    #region Constants

    private const string DUALSENSE_PATH = @"\\?\hid#vid_054c&pid_0ce6#test";
    private const string DUALSHOCK4_PATH = @"\\?\hid#vid_054c&pid_05c4#test";
    private const int HID_DEVICE_DESCRIBE_FAILED = 5000;

    private static readonly TimeSpan WAIT_TIMEOUT = TimeSpan.FromSeconds(10);

    #endregion

    #region Helper

    private static PlayStationDeviceProviderOptions Options(FakeTimeProvider time)
        => new()
           {
               TimeProvider = time,
               MinUpdateInterval = TimeSpan.Zero,
               Watch = { Debounce = TimeSpan.Zero },
               SessionRetry = { Enabled = false }
           };

    // The fake time is moved on while waiting to let the debounces of the watcher pass
    private static async Task WaitUntilAsync(Func<bool> condition, FakeTimeProvider time)
    {
        DateTime end = DateTime.UtcNow + WAIT_TIMEOUT;
        while (!condition())
        {
            if (DateTime.UtcNow > end) throw new AssertFailedException("The condition was not met in time.");

            time.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(10);
        }
    }

    private static Color Rgb(float r, float g, float b) => new(1, r, g, b);

    private static void Show(RGBSurface surface, IRGBDevice device, Color color)
    {
        device.Submit([.. Enumerable.Repeat(color, device.Leds.Count)]);
        surface.Update();
    }

    private static bool LastReportIs(TestPlayStationController controller, Func<byte[], bool> condition)
    {
        byte[][] reports = controller.Reports;
        return (reports.Length > 0) && condition(reports[^1]);
    }

    #endregion

    #region Tests

    [TestMethod]
    public async Task TheControllersAreLoaded()
    {
        using TestHidDeviceList devices = new();
        devices.Add(new TestPlayStationController(TestPlayStationController.DUALSENSE, DUALSENSE_PATH, TestPlayStationController.DUALSENSE_USB));
        devices.Add(new TestPlayStationController(TestPlayStationController.DUALSHOCK4, DUALSHOCK4_PATH, TestPlayStationController.BLUETOOTH));
        await using PlayStationDeviceProvider provider = new(Options(new FakeTimeProvider()));

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        IRGBDevice dualSense = result.Devices.Single(x => x.Id == new DeviceId("PlayStation", $"path:{DUALSENSE_PATH}"));
        IRGBDevice dualShock4 = result.Devices.Single(x => x.Id == new DeviceId("PlayStation", $"path:{DUALSHOCK4_PATH}"));

        PlayStationRGBDeviceInfo info = (PlayStationRGBDeviceInfo)dualSense.DeviceInfo;
        Assert.AreEqual((RGBDeviceType.GameController, "Sony", "DualSense"), (info.DeviceType, info.Manufacturer, info.Model));
        Assert.AreEqual((PlayStationControllerType.DualSense, PlayStationTransport.Usb), (info.ControllerType, info.Transport));
        Assert.AreEqual(new UsbId(0x054C, 0x0CE6), info.UsbId);
        CollectionAssert.AreEqual(Enumerable.Range(0, 6).Select(x => LedId.GameController1 + x).ToArray(), dualSense.Leds.Select(x => x.Id).ToArray());

        info = (PlayStationRGBDeviceInfo)dualShock4.DeviceInfo;
        Assert.AreEqual((PlayStationControllerType.DualShock4, PlayStationTransport.Bluetooth), (info.ControllerType, info.Transport));
        Assert.AreEqual(new UsbId(0x054C, 0x05C4), info.UsbId);
        CollectionAssert.AreEqual(new[] { LedId.GameController1 }, dualShock4.Leds.Select(x => x.Id).ToArray());
    }

    [TestMethod]
    public async Task TheDualSenseIsWritten()
    {
        using TestHidDeviceList devices = new();
        TestPlayStationController controller = new(TestPlayStationController.DUALSENSE, DUALSENSE_PATH, TestPlayStationController.DUALSENSE_USB);
        devices.Add(controller);
        FakeTimeProvider time = new();
        await using PlayStationDeviceProvider provider = new(Options(time));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);

        IRGBDevice device = provider.Devices.Single();
        device.Submit([Rgb(1, 0.5f, 0), Rgb(1, 1, 1), Rgb(0, 0, 0), Rgb(0, 0, 0.2f), Rgb(0, 0, 0), Rgb(1, 0, 0)]);
        surface.Update();

        await WaitUntilAsync(() => LastReportIs(controller, x => (x[44] == 0b10101) && (x[45] == 255) && (x[46] == 128) && (x[47] == 0)), time);

        // Only the first report fades out the light of the connect
        byte[][] reports = controller.Reports;
        Assert.AreEqual(0x02, reports[0][39]);
        Assert.IsTrue(reports.Skip(1).All(x => x[39] == 0));
        Assert.IsTrue(reports.All(x => (x.Length == DualSenseUpdateQueue.USB_REPORT_LENGTH) && (x[0] == 0x02)));
    }

    [TestMethod]
    public async Task ABluetoothControllerGetsBluetoothReports()
    {
        using TestHidDeviceList devices = new();
        TestPlayStationController controller = new(TestPlayStationController.DUALSENSE, DUALSENSE_PATH, TestPlayStationController.BLUETOOTH);
        devices.Add(controller);
        FakeTimeProvider time = new();
        await using PlayStationDeviceProvider provider = new(Options(time));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);

        IRGBDevice device = provider.Devices.Single();
        device.Submit([.. Enumerable.Repeat(Rgb(0, 1, 0), device.Leds.Count)]);
        surface.Update();

        await WaitUntilAsync(() => LastReportIs(controller, x => x[48] == 255), time);

        byte[][] reports = controller.Reports;
        Assert.IsTrue(reports.All(x => (x.Length == DualSenseUpdateQueue.BLUETOOTH_REPORT_LENGTH) && (x[0] == 0x31)));

        // The sequence number counts up
        CollectionAssert.AreEqual(Enumerable.Range(0, reports.Length).Select(x => (byte)((x & 0x0F) << 4)).ToArray(), reports.Select(x => x[1]).ToArray());
    }

    [TestMethod]
    public async Task TheDualShock4IsWritten()
    {
        using TestHidDeviceList devices = new();
        TestPlayStationController controller = new(TestPlayStationController.DUALSHOCK4, DUALSHOCK4_PATH, TestPlayStationController.DUALSHOCK4_USB);
        devices.Add(controller);
        FakeTimeProvider time = new();
        await using PlayStationDeviceProvider provider = new(Options(time));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);

        provider.Devices.Single().Submit([Rgb(0, 0, 1)]);
        surface.Update();

        await WaitUntilAsync(() => LastReportIs(controller, x => (x[0] == 0x05) && (x[1] == 0x02) && x[6..9].SequenceEqual(new byte[] { 0, 0, 255 })), time);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task BluetoothControllersAreOnlyLoadedIfEnabled(bool isEnabled)
    {
        using TestHidDeviceList devices = new();
        TestPlayStationController bluetooth = new(TestPlayStationController.DUALSHOCK4, DUALSHOCK4_PATH, TestPlayStationController.BLUETOOTH);
        devices.Add(new TestPlayStationController(TestPlayStationController.DUALSENSE, DUALSENSE_PATH, TestPlayStationController.DUALSENSE_USB));
        devices.Add(bluetooth);
        PlayStationDeviceProviderOptions options = Options(new FakeTimeProvider());
        options.IsBluetoothEnabled = isEnabled;
        await using PlayStationDeviceProvider provider = new(options);

        ProviderStartResult result = await provider.StartAsync();

        PlayStationTransport[] expected = isEnabled ? [PlayStationTransport.Usb, PlayStationTransport.Bluetooth] : [PlayStationTransport.Usb];
        CollectionAssert.AreEquivalent(expected, result.Devices.Select(x => ((PlayStationRGBDeviceInfo)x.DeviceInfo).Transport).ToArray());

        await provider.StopAsync();
        Assert.IsEmpty(bluetooth.Reports);
    }

    [TestMethod]
    public async Task AnExclusivelyOpenedControllerIsLoadedOnceItIsFree()
    {
        using TestHidDeviceList devices = new();
        TestPlayStationController controller = new(TestPlayStationController.DUALSENSE, DUALSENSE_PATH, TestPlayStationController.DUALSENSE_USB) { IsOpenedExclusively = true };
        devices.Add(controller);
        TestLogger logger = new();
        FakeTimeProvider time = new();
        await using PlayStationDeviceProvider provider = new(Options(time), logger);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        Assert.IsEmpty(result.Devices);

        int seen = devices.Enumerations;
        await WaitUntilAsync(() => devices.Enumerations >= (seen + 2), time);
        Assert.IsEmpty(provider.Devices);
        Assert.AreEqual(1, logger.Count(HID_DEVICE_DESCRIBE_FAILED));

        // The device list does not change when the other application closes the controller
        controller.IsOpenedExclusively = false;
        await WaitUntilAsync(() => provider.Devices.Length == 1, time);
    }

    [TestMethod]
    public async Task TheLightOfTheConnectIsFadedOutAgainAfterAReplug()
    {
        using TestHidDeviceList devices = new();
        TestPlayStationController controller = new(TestPlayStationController.DUALSENSE, DUALSENSE_PATH, TestPlayStationController.DUALSENSE_USB);
        devices.Add(controller);
        FakeTimeProvider time = new();
        await using PlayStationDeviceProvider provider = new(Options(time));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);

        IRGBDevice device = provider.Devices.Single();
        Show(surface, device, Rgb(0, 1, 0));
        await WaitUntilAsync(() => LastReportIs(controller, x => x[46] == 255), time);

        controller.IsPluggedIn = false;
        devices.Remove(controller);
        await WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Disconnected, time);

        int seen = controller.Reports.Length;
        controller.IsPluggedIn = true;
        devices.Add(controller);
        await WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Connected, time);

        surface.Update();
        await WaitUntilAsync(() => controller.Reports.Skip(seen).Any(x => x[39] == 0x02), time);
    }

    [TestMethod]
    public async Task TheControllerIsTurnedOffWhenTheProviderStops()
    {
        using TestHidDeviceList devices = new();
        TestPlayStationController controller = new(TestPlayStationController.DUALSENSE, DUALSENSE_PATH, TestPlayStationController.DUALSENSE_USB);
        devices.Add(controller);
        FakeTimeProvider time = new();
        await using PlayStationDeviceProvider provider = new(Options(time));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);

        IRGBDevice device = provider.Devices.Single();
        device.Submit([.. Enumerable.Repeat(Rgb(1, 1, 1), device.Leds.Count)]);
        surface.Update();
        await WaitUntilAsync(() => LastReportIs(controller, x => x[45] == 255), time);

        await provider.StopAsync();

        Assert.IsTrue(LastReportIs(controller, x => (x[44] == 0) && x[45..48].SequenceEqual(new byte[] { 0, 0, 0 })));
        Assert.AreEqual(0, controller.OpenStreams);
    }

    [TestMethod]
    public async Task ReleasingTheControlStopsWritingTheController()
    {
        using TestHidDeviceList devices = new();
        TestPlayStationController controller = new(TestPlayStationController.DUALSENSE, DUALSENSE_PATH, TestPlayStationController.DUALSENSE_USB);
        devices.Add(controller);
        FakeTimeProvider time = new();
        await using PlayStationDeviceProvider provider = new(Options(time));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);

        IRGBDevice device = provider.Devices.Single();
        Show(surface, device, Rgb(0, 1, 0));
        await WaitUntilAsync(() => LastReportIs(controller, x => x[46] == 255), time);

        await provider.ReleaseControlAsync();
        int seen = controller.Reports.Length;
        Show(surface, device, Rgb(1, 0, 0));
        time.Advance(TimeSpan.FromSeconds(1));
        await Task.Delay(100);

        Assert.AreEqual(seen, controller.Reports.Length);

        // Closed, so an application that needs the controller exclusively can open it
        Assert.AreEqual(0, controller.OpenStreams);

        await provider.ResumeControlAsync();
        await WaitUntilAsync(() => LastReportIs(controller, x => x[45] == 255), time);
    }

    [TestMethod]
    public async Task AControllerStillInUseWhenTheControlIsResumedReconnectsOnceItIsFree()
    {
        using TestHidDeviceList devices = new();
        TestPlayStationController controller = new(TestPlayStationController.DUALSENSE, DUALSENSE_PATH, TestPlayStationController.DUALSENSE_USB);
        devices.Add(controller);
        FakeTimeProvider time = new();
        await using PlayStationDeviceProvider provider = new(Options(time));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);

        IRGBDevice device = provider.Devices.Single();
        Show(surface, device, Rgb(0, 1, 0));
        await WaitUntilAsync(() => LastReportIs(controller, x => x[46] == 255), time);

        await provider.ReleaseControlAsync();
        controller.IsOpenedExclusively = true;
        await provider.ResumeControlAsync();
        await WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Disconnected, time);

        int seen = controller.Reports.Length;
        controller.IsOpenedExclusively = false;
        await WaitUntilAsync(() => controller.Reports.Skip(seen).Any(x => x[46] == 255), time);

        Assert.AreSame(device, provider.Devices.Single());
        Assert.AreEqual(DeviceConnectionState.Connected, device.ConnectionState);
    }

    [TestMethod]
    public async Task AReleasedControllerIsNotTurnedOffWhenTheProviderStops()
    {
        using TestHidDeviceList devices = new();
        TestPlayStationController controller = new(TestPlayStationController.DUALSENSE, DUALSENSE_PATH, TestPlayStationController.DUALSENSE_USB);
        devices.Add(controller);
        FakeTimeProvider time = new();
        await using PlayStationDeviceProvider provider = new(Options(time));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);

        Show(surface, provider.Devices.Single(), Rgb(0, 1, 0));
        await WaitUntilAsync(() => LastReportIs(controller, x => x[46] == 255), time);

        await provider.ReleaseControlAsync();
        int seen = controller.Reports.Length;
        await provider.StopAsync();

        Assert.AreEqual(seen, controller.Reports.Length);
    }

    #endregion
}
