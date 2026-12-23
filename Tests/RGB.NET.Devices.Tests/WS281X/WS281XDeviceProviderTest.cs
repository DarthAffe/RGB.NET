using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.WS281X;
using RGB.NET.Devices.WS281X.Arduino;
using RGB.NET.Devices.WS281X.Protocol;

namespace RGB.NET.Devices.Tests.WS281X;

[TestClass]
public class WS281XDeviceProviderTest
{
    #region Constants

    private const string PORT = "COM3";

    // A device that does not answer costs this in real time
    private static readonly TimeSpan CONNECT_TIMEOUT = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan REQUEST_TIMEOUT = TimeSpan.FromMilliseconds(500);

    private static readonly TimeSpan FALLBACK_INTERVAL = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan DEBOUNCE = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan HEARTBEAT_INTERVAL = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan WAIT_TIMEOUT = TimeSpan.FromSeconds(10);

    #endregion

    #region Helper

    private static WS281XDeviceProviderOptions Options(FakeTimeProvider time, params WS281XDeviceDefinition[] definitions)
        => new()
           {
               DeviceDefinitions = [.. definitions],
               ConnectTimeout = CONNECT_TIMEOUT,
               RequestTimeout = REQUEST_TIMEOUT,
               TimeProvider = time,
               Watch = { FallbackPollInterval = FALLBACK_INTERVAL, Debounce = TimeSpan.Zero },
               SessionRetry = { Enabled = false }
           };

    private static WS281XDeviceProvider Provider(WS281XDeviceProviderOptions options, TestSerialPorts ports, TestLogger logger = null)
        => new(options, logger, ports.Open);

    private static TestSerialPorts Ports(TestSerialDevice device, string port = PORT)
    {
        TestSerialPorts ports = new();
        ports.Devices[port] = device;
        return ports;
    }

    // The fake time is moved on while waiting to let heartbeats, debounces and fallback polls happen
    private static async Task WaitUntilAsync(Func<bool> condition, FakeTimeProvider time, TimeSpan step)
    {
        DateTime end = DateTime.UtcNow + WAIT_TIMEOUT;
        while (!condition())
        {
            if (DateTime.UtcNow > end) throw new AssertFailedException("The condition was not met in time.");

            time.Advance(step);
            await Task.Delay(10);
        }
    }

    private static Color Rgb(float r, float g, float b) => new(1, r, g, b);

    private static void SetColors(RGBSurface surface, IRGBDevice device, Color color)
    {
        device.Submit([.. Enumerable.Repeat(color, device.Leds.Count)]);
        surface.Update();
    }

    private static bool LastShowIs(TestArduino arduino, params byte[][] channels)
    {
        byte[][][] shows = arduino.Shows;
        return (shows.Length > 0) && shows[^1].Zip(channels).All(x => x.First.SequenceEqual(x.Second));
    }

    #endregion

    #region Tests

    [TestMethod]
    public void TheOptionsAreValidated()
    {
        static void AssertInvalid(WS281XDeviceProviderOptions options) => Assert.ThrowsExactly<ArgumentException>(() => new WS281XDeviceProvider(options));

        // The last definition is the invalid one, it is skipped instead of failing the provider
        static void AssertSkipped(string property, params WS281XDeviceDefinition[] definitions)
        {
            WS281XDeviceProviderOptions options = new() { DeviceDefinitions = [.. definitions] };

            OptionsProblem problem = options.GetProblems().Single();
            Assert.AreSame(definitions[^1], problem.Definition, problem.Message);
            Assert.AreEqual(property, problem.Property, problem.Message);

            using WS281XDeviceProvider provider = new(options);
        }

        AssertInvalid(new WS281XDeviceProviderOptions { DeviceDefinitions = null! });
        AssertInvalid(new WS281XDeviceProviderOptions { DeviceDefinitions = [null!] });
        AssertInvalid(new WS281XDeviceProviderOptions { ConnectTimeout = TimeSpan.Zero });
        AssertInvalid(new WS281XDeviceProviderOptions { RequestTimeout = TimeSpan.Zero });
        AssertInvalid(new WS281XDeviceProviderOptions { RequestTimeout = Timeout.InfiniteTimeSpan });

        AssertSkipped(nameof(ArduinoWS281XDeviceDefinition.Port), new ArduinoWS281XDeviceDefinition(" "));
        AssertSkipped(nameof(ArduinoWS281XDeviceDefinition.BaudRate), new ArduinoWS281XDeviceDefinition(PORT, 0));
        AssertSkipped(nameof(ArduinoWS281XDeviceDefinition.Port), new ArduinoWS281XDeviceDefinition(PORT), new ArduinoWS281XDeviceDefinition(PORT, 9600));

        // Ports are only case-insensitive on Windows
        if (OperatingSystem.IsWindows())
            AssertSkipped(nameof(ArduinoWS281XDeviceDefinition.Port), new ArduinoWS281XDeviceDefinition("COM3"), new ArduinoWS281XDeviceDefinition("com3"));
        else
            Assert.IsEmpty(new WS281XDeviceProviderOptions { DeviceDefinitions = [new ArduinoWS281XDeviceDefinition("/dev/ttyUSB0"), new ArduinoWS281XDeviceDefinition("/dev/ttyusb0")] }.GetProblems());

        // The rate of the sketch
        Assert.AreEqual(500000, new ArduinoWS281XDeviceDefinition(PORT).BaudRate);

        using WS281XDeviceProvider provider = new(new WS281XDeviceProviderOptions
                                                  {
                                                      DeviceDefinitions = [new ArduinoWS281XDeviceDefinition("COM3"),
                                                                           new ArduinoWS281XDeviceDefinition("/dev/ttyUSB0", 9600)]
                                                  });
        Assert.AreEqual("WS281X", provider.Name);
        Assert.IsFalse(provider.SupportsControlHandoff);
    }

    [TestMethod]
    public async Task TheChannelsOfAnArduinoAreLoaded()
    {
        using TestHidDeviceList devices = new();
        using TestArduino arduino = new(3, 0, 2);
        await using WS281XDeviceProvider provider = Provider(Options(new FakeTimeProvider(), new ArduinoWS281XDeviceDefinition(PORT, 9600)), Ports(arduino));

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        IRGBDevice[] loaded = [.. result.Devices.OrderBy(x => ((WS281XRGBDeviceInfo)x.DeviceInfo).Channel)];
        CollectionAssert.AreEqual(new[] { "WS281X:port:COM3:1", "WS281X:port:COM3:3" }, loaded.Select(x => x.Id.ToString()).ToArray());
        CollectionAssert.AreEqual(new[] { 3, 2 }, loaded.Select(x => x.Leds.Count).ToArray());
        CollectionAssert.AreEquivalent(new[] { "Arduino WS2812 USB", "Arduino WS2812 USB (2)" }, loaded.Select(x => x.DeviceInfo.DeviceName).ToArray());

        WS281XRGBDeviceInfo info = (WS281XRGBDeviceInfo)loaded[1].DeviceInfo;
        Assert.AreEqual(RGBDeviceType.LedStripe, info.DeviceType);
        Assert.AreEqual("Arduino", info.Manufacturer);
        Assert.AreEqual("WS2812 USB", info.Model);
        Assert.AreEqual(PORT, info.Address);
        Assert.AreEqual(3, info.Channel);

        Assert.AreEqual(9600, arduino.BaudRate);

        await provider.StopAsync();
        Assert.IsFalse(arduino.IsOpen);
    }

    [TestMethod]
    public async Task TheDefinitionOverridesTheNames()
    {
        using TestHidDeviceList devices = new();
        using TestArduino arduino = new(3);
        await using WS281XDeviceProvider provider = Provider(Options(new FakeTimeProvider(), new ArduinoWS281XDeviceDefinition(PORT) { Manufacturer = "Vendor", Model = "Shelf" }), Ports(arduino));

        IRGBDevice device = (await provider.StartAsync()).Devices.Single();

        Assert.AreEqual("Vendor", device.DeviceInfo.Manufacturer);
        Assert.AreEqual("Shelf", device.DeviceInfo.Model);
        Assert.AreEqual("Vendor Shelf", device.DeviceInfo.DeviceName);
    }

    [TestMethod]
    public async Task AnArduinoThatIsStillBootingIsAskedAgain()
    {
        using TestHidDeviceList devices = new();
        using TestArduino arduino = new(3) { WritesMissedWhileBooting = 2 };
        WS281XDeviceProviderOptions options = Options(new FakeTimeProvider(), new ArduinoWS281XDeviceDefinition(PORT));

        // Every missed request is asked again after a quarter of a second
        options.ConnectTimeout = TimeSpan.FromSeconds(2);
        await using WS281XDeviceProvider provider = Provider(options, Ports(arduino));

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(3, result.Devices.Single().Leds.Count);
        Assert.AreEqual(1, arduino.OpenCount);
    }

    [TestMethod]
    public async Task ABootMessageIsNotTakenForAnOutdatedSketch()
    {
        using TestHidDeviceList devices = new();
        using TestArduino arduino = new(3) { WritesMissedWhileBooting = 1, BootMessage = "boot -> 0x0400\r\n" };
        TestLogger logger = new();
        await using WS281XDeviceProvider provider = Provider(Options(new FakeTimeProvider(), new ArduinoWS281XDeviceDefinition(PORT)), Ports(arduino), logger);

        ProviderStartResult result = await provider.StartAsync();

        Assert.HasCount(1, result.Devices);
        Assert.AreEqual(0, logger.Count(9002));
    }

    [TestMethod]
    public async Task WritesMayTakeAsLongAsARequest()
    {
        using TestHidDeviceList devices = new();
        using TestArduino arduino = new(3);
        await using WS281XDeviceProvider provider = Provider(Options(new FakeTimeProvider(), new ArduinoWS281XDeviceDefinition(PORT)), Ports(arduino));

        await provider.StartAsync();

        // All LEDs of a long stripe take longer than the requests of the handshake
        Assert.AreEqual(REQUEST_TIMEOUT, arduino.WriteTimeout);
    }

    [TestMethod]
    public async Task StoppingDoesNotWaitForAnArduinoThatDoesNotAnswer()
    {
        using TestHidDeviceList devices = new();
        using TestArduino arduino = new(3) { IsHung = true };
        WS281XDeviceProviderOptions options = Options(new FakeTimeProvider(), new ArduinoWS281XDeviceDefinition(PORT));
        options.ConnectTimeout = TimeSpan.FromSeconds(30);
        await using WS281XDeviceProvider provider = Provider(options, Ports(arduino));

        Task start = provider.StartAsync();
        await WaitUntilAsync(() => arduino.IsOpen, new FakeTimeProvider(), TimeSpan.Zero);

        await provider.StopAsync().WaitAsync(WAIT_TIMEOUT);
        await start.ContinueWith(_ => { }, TaskScheduler.Default).WaitAsync(WAIT_TIMEOUT);

        Assert.IsFalse(arduino.IsOpen);
    }

    [TestMethod]
    public async Task StoppingTurnsTheLedsOff()
    {
        using TestHidDeviceList devices = new();
        using TestArduino arduino = new(2, 0, 1);
        FakeTimeProvider time = new();
        await using WS281XDeviceProvider provider = Provider(Options(time, new ArduinoWS281XDeviceDefinition(PORT)), Ports(arduino));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);

        foreach (IRGBDevice device in provider.Devices)
            SetColors(surface, device, Rgb(1, 0, 0));
        await WaitUntilAsync(() => LastShowIs(arduino, [255, 0, 0, 255, 0, 0], [], [255, 0, 0]), time, TimeSpan.Zero);

        await provider.StopAsync();

        Assert.IsTrue(LastShowIs(arduino, [0, 0, 0, 0, 0, 0], [], [0, 0, 0]));
        Assert.IsFalse(arduino.IsOpen);
    }

    [TestMethod]
    public async Task TheChannelsAreShownTogether()
    {
        using TestHidDeviceList devices = new();
        using TestArduino arduino = new(3, 2);
        FakeTimeProvider time = new();
        await using WS281XDeviceProvider provider = Provider(Options(time, new ArduinoWS281XDeviceDefinition(PORT)), Ports(arduino));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);

        IRGBDevice[] loaded = [.. provider.Devices.OrderBy(x => ((WS281XRGBDeviceInfo)x.DeviceInfo).Channel)];
        loaded[0].Submit([Rgb(1, 0, 0), Rgb(0, 1, 0), Rgb(0, 0, 1)]);
        loaded[1].Submit([Rgb(1, 1, 1), Rgb(1, 0, 1)]);
        surface.Update();

        await WaitUntilAsync(() => LastShowIs(arduino, [255, 0, 0, 0, 255, 0, 0, 0, 255], [255, 255, 255, 255, 0, 255]), time, TimeSpan.Zero);

        // Both channels in one show, and nothing sent while it showed
        Assert.IsTrue(arduino.Shows.Any(x => x[0].Any(c => c != 0) && x[1].Any(c => c != 0)));
        Assert.AreEqual(0, arduino.WritesWhileShowing);
    }

    [TestMethod]
    public async Task ABrokenFrameIsSentAgain()
    {
        using TestHidDeviceList devices = new();
        using TestArduino arduino = new(2);
        FakeTimeProvider time = new();
        await using WS281XDeviceProvider provider = Provider(Options(time, new ArduinoWS281XDeviceDefinition(PORT)), Ports(arduino));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);

        IRGBDevice device = provider.Devices.Single();
        arduino.BreaksNextSet = true;
        SetColors(surface, device, Rgb(0, 1, 0));

        await WaitUntilAsync(() => LastShowIs(arduino, [0, 255, 0, 0, 255, 0]), time, HEARTBEAT_INTERVAL);

        // The broken one was shown with the wrong color first
        Assert.IsFalse(arduino.BreaksNextSet);
        Assert.IsGreaterThanOrEqualTo(2, arduino.Shows.Length);
        Assert.AreEqual(DeviceConnectionState.Connected, device.ConnectionState);
        Assert.AreEqual(1, arduino.OpenCount);
    }

    [TestMethod]
    public async Task ALostByteDoesNotCostTheConnection()
    {
        using TestHidDeviceList devices = new();
        using TestArduino arduino = new(4);
        FakeTimeProvider time = new();
        await using WS281XDeviceProvider provider = Provider(Options(time, new ArduinoWS281XDeviceDefinition(PORT)), Ports(arduino));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);

        IRGBDevice device = provider.Devices.Single();
        arduino.LosesByteOfNextSet = true;
        SetColors(surface, device, Rgb(0, 1, 0));

        await WaitUntilAsync(() => LastShowIs(arduino, [0, 255, 0, 0, 255, 0, 0, 255, 0, 0, 255, 0]), time, HEARTBEAT_INTERVAL);

        // The SET was refused and the SHOW behind it never answered
        Assert.IsFalse(arduino.LosesByteOfNextSet);
        Assert.AreEqual(DeviceConnectionState.Connected, device.ConnectionState);
        Assert.AreEqual(1, arduino.OpenCount);
    }

    [TestMethod]
    public async Task AnArduinoThatStopsAnsweringIsConnectedAgain()
    {
        using TestHidDeviceList devices = new();
        using TestArduino arduino = new(2);
        FakeTimeProvider time = new();
        await using WS281XDeviceProvider provider = Provider(Options(time, new ArduinoWS281XDeviceDefinition(PORT)), Ports(arduino));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);

        IRGBDevice device = provider.Devices.Single();
        arduino.IsHung = true;
        SetColors(surface, device, Rgb(0, 0, 1));
        await WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Disconnected, time, HEARTBEAT_INTERVAL);

        // The port stays and is opened again with the fallback poll
        arduino.IsHung = false;
        await WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Connected, time, FALLBACK_INTERVAL);

        surface.Update();
        await WaitUntilAsync(() => LastShowIs(arduino, [0, 0, 255, 0, 0, 255]), time, TimeSpan.Zero);
    }

    [TestMethod]
    public async Task AnArduinoPluggedInLaterIsFound()
    {
        using TestHidDeviceList devices = new();
        TestSerialPorts ports = new();
        FakeTimeProvider time = new();
        await using WS281XDeviceProvider provider = Provider(Options(time, new ArduinoWS281XDeviceDefinition(PORT)), ports);

        ProviderStartResult result = await provider.StartAsync();
        Assert.AreEqual(ProviderState.Ready, result.State);
        Assert.IsEmpty(result.Devices);

        using TestArduino arduino = new(4);
        ports.Devices[PORT] = arduino;
        devices.RaiseChanged();
        await WaitUntilAsync(() => provider.Devices.Length == 1, time, DEBOUNCE);

        Assert.AreEqual(4, provider.Devices.Single().Leds.Count);
    }

    [TestMethod]
    public async Task APortThatDoesntAnswerIsOnlyOpenedAgainWhenSomethingChanges()
    {
        using TestHidDeviceList devices = new();
        using TestArduino arduino = new(3) { IsHung = true };
        FakeTimeProvider time = new();
        await using WS281XDeviceProvider provider = Provider(Options(time, new ArduinoWS281XDeviceDefinition(PORT)), Ports(arduino));

        ProviderStartResult result = await provider.StartAsync();
        Assert.IsEmpty(result.Devices);

        // Opening the port restarts the Arduino, it is left alone
        time.Advance(FALLBACK_INTERVAL / 2);
        await Task.Delay(100);
        Assert.AreEqual(1, arduino.OpenCount);

        devices.RaiseChanged();
        await WaitUntilAsync(() => arduino.OpenCount == 2, time, DEBOUNCE);

        arduino.IsHung = false;
        await WaitUntilAsync(() => provider.Devices.Length == 1, time, FALLBACK_INTERVAL);
    }

    [TestMethod]
    public async Task ADeviceThatKeepsSendingSomethingElseIsGivenUpOn()
    {
        using TestHidDeviceList devices = new();
        using TestChattyDevice gps = new();
        TestLogger logger = new();
        await using WS281XDeviceProvider provider = Provider(Options(new FakeTimeProvider(), new ArduinoWS281XDeviceDefinition(PORT)), Ports(gps), logger);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        Assert.IsEmpty(result.Devices);
        Assert.AreEqual(1, logger.Count(9000));
        Assert.IsFalse(gps.IsOpen);
    }

    [TestMethod]
    public async Task AnOutdatedSketchIsReportedOnce()
    {
        using TestHidDeviceList devices = new();
        using TestV1Arduino arduino = new();
        TestLogger logger = new();
        FakeTimeProvider time = new();
        await using WS281XDeviceProvider provider = Provider(Options(time, new ArduinoWS281XDeviceDefinition(PORT)), Ports(arduino), logger);

        ProviderStartResult result = await provider.StartAsync();
        Assert.IsEmpty(result.Devices);

        devices.RaiseChanged();
        await WaitUntilAsync(() => arduino.OpenCount == 2, time, DEBOUNCE);
        await WaitUntilAsync(() => !arduino.IsOpen, time, TimeSpan.Zero);

        Assert.AreEqual(1, logger.Count(9002));
        Assert.AreEqual(0, logger.Count(9000));
        Assert.IsEmpty(provider.Devices);
    }

    [TestMethod]
    public async Task ChannelsWithMoreLedsThanTheStripeIdsAreCut()
    {
        using TestHidDeviceList devices = new();
        using TestArduino arduino = new(3000);
        TestLogger logger = new();
        await using WS281XDeviceProvider provider = Provider(Options(new FakeTimeProvider(), new ArduinoWS281XDeviceDefinition(PORT)), Ports(arduino), logger);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(StripeLeds.MAX_LEDS, result.Devices.Single().Leds.Count);
        Assert.AreEqual(1, logger.Count(9003));
    }

    #endregion
}
