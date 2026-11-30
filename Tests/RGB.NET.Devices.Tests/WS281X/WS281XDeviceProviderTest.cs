using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.WS281X;
using RGB.NET.Devices.WS281X.Arduino;

namespace RGB.NET.Devices.Tests.WS281X;

[TestClass]
public class WS281XDeviceProviderTest
{
    #region Constants

    private const string PORT = "COM3";

    private static readonly TimeSpan POLL_INTERVAL = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan HEARTBEAT_INTERVAL = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan WAIT_TIMEOUT = TimeSpan.FromSeconds(5);

    #endregion

    #region Helper

    private static WS281XDeviceProviderOptions Options(FakeTimeProvider time, params WS281XDeviceDefinition[] definitions)
        => new()
           {
               DeviceDefinitions = [.. definitions],
               TimeProvider = time,
               Watch = { PollInterval = POLL_INTERVAL, Debounce = TimeSpan.Zero },
               SessionRetry = { Enabled = false }
           };

    private static WS281XDeviceProvider Provider(WS281XDeviceProviderOptions options, TestSerialPorts ports)
        => new(options, null, ports.Open);

    private static TestSerialPorts Ports(TestSerialDevice device, string port = PORT)
    {
        TestSerialPorts ports = new();
        ports.Devices[port] = device;
        return ports;
    }

    // the fake time is moved on while waiting, so polls and heartbeats happen
    private static async Task WaitUntilAsync(Func<bool> condition, FakeTimeProvider time, TimeSpan step)
    {
        DateTime end = DateTime.UtcNow + WAIT_TIMEOUT;
        while (!condition())
        {
            if (DateTime.UtcNow > end) throw new AssertFailedException("The condition wasn't met in time.");

            time.Advance(step);
            await Task.Delay(10);
        }
    }

    private static Color Rgb(float r, float g, float b) => new(1, r, g, b);

    private static void SetColors(RGBSurface surface, IRGBDevice device, Color color, int index = -1, Color other = default)
    {
        Color[] colors = [.. Enumerable.Repeat(color, device.Leds.Count)];
        if (index >= 0)
            colors[index] = other;

        device.Submit(colors);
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
        static void AssertInvalidDefinitions(params WS281XDeviceDefinition[] definitions) => AssertInvalid(new WS281XDeviceProviderOptions { DeviceDefinitions = [.. definitions] });

        AssertInvalid(new WS281XDeviceProviderOptions { DeviceDefinitions = null! });
        AssertInvalidDefinitions((WS281XDeviceDefinition)null);
        AssertInvalid(new WS281XDeviceProviderOptions { ConnectTimeout = TimeSpan.Zero });
        AssertInvalid(new WS281XDeviceProviderOptions { RequestTimeout = TimeSpan.Zero });
        AssertInvalid(new WS281XDeviceProviderOptions { RequestTimeout = Timeout.InfiniteTimeSpan });

        AssertInvalidDefinitions(new ArduinoWS281XDeviceDefinition(" "));
        AssertInvalidDefinitions(new ArduinoWS281XDeviceDefinition(PORT, 0));
        AssertInvalidDefinitions(new ArduinoWS281XDeviceDefinition(PORT), new ArduinoWS281XDeviceDefinition(PORT, 9600));

        // ports are only case-insensitive on Windows
        if (OperatingSystem.IsWindows())
            AssertInvalidDefinitions(new ArduinoWS281XDeviceDefinition("COM3"), new ArduinoWS281XDeviceDefinition("com3"));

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
        TestArduino arduino = new(3, 0, 2);
        await using WS281XDeviceProvider provider = Provider(Options(new FakeTimeProvider(), new ArduinoWS281XDeviceDefinition(PORT, 9600)), Ports(arduino));

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        IRGBDevice[] devices = [.. result.Devices.OrderBy(x => ((WS281XRGBDeviceInfo)x.DeviceInfo).Channel)];
        CollectionAssert.AreEqual(new[] { "WS281X:port:COM3:1", "WS281X:port:COM3:3" }, devices.Select(x => x.Id.ToString()).ToArray());
        CollectionAssert.AreEqual(new[] { 3, 2 }, devices.Select(x => x.Leds.Count).ToArray());
        CollectionAssert.AreEquivalent(new[] { "Arduino WS2812 USB", "Arduino WS2812 USB (2)" }, devices.Select(x => x.DeviceInfo.DeviceName).ToArray());

        WS281XRGBDeviceInfo info = (WS281XRGBDeviceInfo)devices[1].DeviceInfo;
        Assert.IsInstanceOfType<ILedStripe>(devices[1]);
        Assert.AreEqual(RGBDeviceType.LedStripe, info.DeviceType);
        Assert.AreEqual("Arduino", info.Manufacturer);
        Assert.AreEqual("WS2812 USB", info.Model);
        Assert.AreEqual(PORT, info.Address);
        Assert.AreEqual(3, info.Channel);

        Assert.AreEqual(9600, arduino.BaudRate);
        Assert.AreEqual(TimeSpan.FromSeconds(2), arduino.Timeout);
        Assert.AreEqual(0, arduino.ProtocolViolations);

        await provider.StopAsync();
        Assert.IsFalse(arduino.IsOpen);
    }

    [TestMethod]
    public async Task TheDefinitionOverridesTheNames()
    {
        TestArduino arduino = new(3);
        await using WS281XDeviceProvider provider = Provider(Options(new FakeTimeProvider(), new ArduinoWS281XDeviceDefinition(PORT) { Manufacturer = "Vendor", Model = "Shelf" }), Ports(arduino));

        IRGBDevice device = (await provider.StartAsync()).Devices.Single();

        Assert.AreEqual("Vendor", device.DeviceInfo.Manufacturer);
        Assert.AreEqual("Shelf", device.DeviceInfo.Model);
        Assert.AreEqual("Vendor Shelf", device.DeviceInfo.DeviceName);
    }

    [TestMethod]
    public async Task ABootPromptDoesntShiftTheAnswers()
    {
        TestArduino arduino = new(3) { PromptsOnBoot = true };
        await using WS281XDeviceProvider provider = Provider(Options(new FakeTimeProvider(), new ArduinoWS281XDeviceDefinition(PORT)), Ports(arduino));

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(3, result.Devices.Single().Leds.Count);
        Assert.AreEqual(0, arduino.ProtocolViolations);
    }

    [TestMethod]
    public async Task EveryArduinoChannelIsSentWithItsOwnLength()
    {
        TestArduino arduino = new(3, 2);
        FakeTimeProvider time = new();
        await using WS281XDeviceProvider provider = Provider(Options(time, new ArduinoWS281XDeviceDefinition(PORT)), Ports(arduino));
        await using RGBSurface surface = new();
        await surface.AddProviderAsync(provider);

        IRGBDevice[] devices = [.. provider.Devices.OrderBy(x => ((WS281XRGBDeviceInfo)x.DeviceInfo).Channel)];
        devices[0].Submit([Rgb(1, 0, 0), Rgb(0, 1, 0), Rgb(0, 0, 1)]);
        devices[1].Submit([Rgb(1, 1, 1), Rgb(1, 0, 1)]);
        surface.Update();

        await WaitUntilAsync(() => LastShowIs(arduino, [255, 0, 0, 0, 255, 0, 0, 0, 255], [255, 255, 255, 255, 0, 255]), time, TimeSpan.Zero);

        CollectionAssert.AreEquivalent(new[] { (1, 9), (2, 6) }, arduino.ChannelWrites);
        Assert.IsLessThanOrEqualTo(arduino.ChannelWrites.Length, arduino.Shows.Length);
        Assert.AreEqual(0, arduino.ProtocolViolations);
    }

    [TestMethod]
    public async Task AnUnpluggedArduinoIsConnectedAgain()
    {
        TestArduino arduino = new(2);
        FakeTimeProvider time = new();
        await using WS281XDeviceProvider provider = Provider(Options(time, new ArduinoWS281XDeviceDefinition(PORT)), Ports(arduino));
        await using RGBSurface surface = new();
        await surface.AddProviderAsync(provider);

        IRGBDevice device = provider.Devices.Single();
        SetColors(surface, device, Rgb(1, 0, 0));
        await WaitUntilAsync(() => LastShowIs(arduino, [255, 0, 0, 255, 0, 0]), time, TimeSpan.Zero);

        // the heartbeat notices it while the colors don't change
        arduino.IsPluggedIn = false;
        await WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Disconnected, time, HEARTBEAT_INTERVAL);

        arduino.IsPluggedIn = true;
        await WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Connected, time, POLL_INTERVAL);
        Assert.AreSame(device, provider.Devices.Single());
        Assert.AreEqual(2, arduino.OpenCount);

        // the restarted controller is black until it's sent the colors again
        surface.Update();
        await WaitUntilAsync(() => LastShowIs(arduino, [255, 0, 0, 255, 0, 0]), time, TimeSpan.Zero);
        Assert.AreEqual(0, arduino.ProtocolViolations);
    }

    [TestMethod]
    public async Task AnArduinoThatStopsAnsweringIsConnectedAgain()
    {
        TestArduino arduino = new(2);
        FakeTimeProvider time = new();
        await using WS281XDeviceProvider provider = Provider(Options(time, new ArduinoWS281XDeviceDefinition(PORT)), Ports(arduino));
        await using RGBSurface surface = new();
        await surface.AddProviderAsync(provider);

        IRGBDevice device = provider.Devices.Single();
        arduino.IsHung = true;
        SetColors(surface, device, Rgb(0, 0, 1));
        await WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Disconnected, time, HEARTBEAT_INTERVAL);

        arduino.IsHung = false;
        await WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Connected, time, POLL_INTERVAL);

        surface.Update();
        await WaitUntilAsync(() => LastShowIs(arduino, [0, 0, 255, 0, 0, 255]), time, TimeSpan.Zero);
        Assert.AreEqual(2, arduino.OpenCount);
    }

    [TestMethod]
    public async Task AnArduinoPluggedInLaterIsFound()
    {
        TestSerialPorts ports = new();
        FakeTimeProvider time = new();
        await using WS281XDeviceProvider provider = Provider(Options(time, new ArduinoWS281XDeviceDefinition(PORT)), ports);

        ProviderStartResult result = await provider.StartAsync();
        Assert.AreEqual(ProviderState.Ready, result.State);
        Assert.IsEmpty(result.Devices);

        ports.Devices[PORT] = new TestArduino(4);
        await WaitUntilAsync(() => provider.Devices.Length == 1, time, POLL_INTERVAL);

        Assert.AreEqual(4, provider.Devices.Single().Leds.Count);
    }

    [TestMethod]
    public async Task AStripeWithOtherLedsIsReplaced()
    {
        TestArduino arduino = new(2);
        FakeTimeProvider time = new();
        await using WS281XDeviceProvider provider = Provider(Options(time, new ArduinoWS281XDeviceDefinition(PORT)), Ports(arduino));
        await using RGBSurface surface = new();
        await surface.AddProviderAsync(provider);

        IRGBDevice device = provider.Devices.Single();
        SetColors(surface, device, Rgb(1, 0, 0));

        // the sketch is changed while it's unplugged
        arduino.IsPluggedIn = false;
        await WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Disconnected, time, HEARTBEAT_INTERVAL);
        arduino.LedCounts = [5];
        arduino.IsPluggedIn = true;
        await WaitUntilAsync(() => provider.Devices.Single().Leds.Count == 5, time, POLL_INTERVAL);

        Assert.AreNotSame(device, provider.Devices.Single());
        Assert.AreEqual(device.Id, provider.Devices.Single().Id);
    }

    #endregion
}
