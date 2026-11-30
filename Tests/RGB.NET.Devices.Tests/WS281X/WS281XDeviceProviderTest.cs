using System;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.WS281X;
using RGB.NET.Devices.WS281X.Arduino;
using RGB.NET.Devices.WS281X.Bitwizard;
using RGB.NET.Devices.WS281X.NodeMCU;

namespace RGB.NET.Devices.Tests.WS281X;

[TestClass]
public class WS281XDeviceProviderTest
{
    #region Constants

    private const string PORT = "COM3";
    private const string HOST = "127.0.0.1";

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

    private static WS281XDeviceProvider Provider(WS281XDeviceProviderOptions options, TestSerialPorts ports, HttpMessageHandler handler = null)
        => new(options, null, ports.Open, handler);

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
        AssertInvalidDefinitions(new ArduinoWS281XDeviceDefinition(PORT), new BitwizardWS281XDeviceDefinition(PORT, 115200, (0, 1)));

        AssertInvalidDefinitions(new BitwizardWS281XDeviceDefinition(PORT, 115200, (-1, 1)));
        AssertInvalidDefinitions(new BitwizardWS281XDeviceDefinition(PORT, 115200, (0, 1), (0, 2)));
        AssertInvalidDefinitions(new BitwizardWS281XDeviceDefinition(PORT, 115200, (0, 0)));
        AssertInvalidDefinitions(new BitwizardWS281XDeviceDefinition(PORT, 115200, (0, 385)));
        AssertInvalidDefinitions(new BitwizardWS281XDeviceDefinition(PORT, 115200, (0, 1)) { MaxStripLength = 0 });

        foreach (string address in new[] { "", " ", "http://node", "node/config", "node?x", "user@node", "node:port" })
            AssertInvalidDefinitions(new NodeMCUWS281XDeviceDefinition(address));
        AssertInvalidDefinitions(new NodeMCUWS281XDeviceDefinition(HOST) { Port = 0 });
        AssertInvalidDefinitions(new NodeMCUWS281XDeviceDefinition(HOST, (NodeMCUUpdateMode)5));
        AssertInvalidDefinitions(new NodeMCUWS281XDeviceDefinition("Node.local"), new NodeMCUWS281XDeviceDefinition("node.local"));

        // ports are only case-insensitive on Windows
        if (OperatingSystem.IsWindows())
            AssertInvalidDefinitions(new ArduinoWS281XDeviceDefinition("COM3"), new ArduinoWS281XDeviceDefinition("com3"));

        using WS281XDeviceProvider provider = new(new WS281XDeviceProviderOptions
                                                  {
                                                      DeviceDefinitions = [new ArduinoWS281XDeviceDefinition("COM3"),
                                                                           new BitwizardWS281XDeviceDefinition("/dev/ttyUSB0", 115200, (0, 384), (1, 10)),
                                                                           new NodeMCUWS281XDeviceDefinition("node.local:8080", NodeMCUUpdateMode.Http)]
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

    [TestMethod]
    public async Task OnlyTheChangedLedsAreSentToABitwizardController()
    {
        TestBitwizard bitwizard = new();
        FakeTimeProvider time = new();
        BitwizardWS281XDeviceDefinition definition = new("COM4", 115200, (0, 2), (1, 3)) { MaxStripLength = 10 };
        await using WS281XDeviceProvider provider = Provider(Options(time, definition), Ports(bitwizard, "COM4"));
        await using RGBSurface surface = new();
        await surface.AddProviderAsync(provider);

        IRGBDevice[] devices = [.. provider.Devices.OrderBy(x => ((WS281XRGBDeviceInfo)x.DeviceInfo).Channel)];
        CollectionAssert.AreEqual(new[] { "WS281X:port:COM4:0", "WS281X:port:COM4:1" }, devices.Select(x => x.Id.ToString()).ToArray());
        CollectionAssert.AreEqual(new[] { 2, 3 }, devices.Select(x => x.Leds.Count).ToArray());
        Assert.AreEqual("Bitwizard", devices[0].DeviceInfo.Manufacturer);

        // the other stripe is sent black with the same frame
        SetColors(surface, devices[1], Rgb(1, 0, 0));
        await WaitUntilAsync(() => bitwizard.Commands.Length == 5, time, TimeSpan.Zero);
        CollectionAssert.AreEquivalent(new[] { "pix 0 000000", "pix 1 000000", "pix 10 FF0000", "pix 11 FF0000", "pix 12 FF0000" }, bitwizard.Commands);

        SetColors(surface, devices[1], Rgb(1, 0, 0), 1, Rgb(0, 0, 1));
        await WaitUntilAsync(() => bitwizard.Commands.Length == 6, time, TimeSpan.Zero);
        Assert.AreEqual("pix 11 0000FF", bitwizard.Commands[^1]);
        Assert.AreEqual(0, bitwizard.ProtocolViolations);
    }

    [TestMethod]
    public async Task TheChannelsOfANodeMCUAreSentThroughUdp()
    {
        using TestNodeMCU node = new() { LedCounts = [2, 0, 3] };
        FakeTimeProvider time = new();
        await using WS281XDeviceProvider provider = Provider(Options(time, new NodeMCUWS281XDeviceDefinition(HOST) { Port = node.Port }), new TestSerialPorts(), node);
        await using RGBSurface surface = new();
        await surface.AddProviderAsync(provider);

        IRGBDevice[] devices = [.. provider.Devices.OrderBy(x => ((WS281XRGBDeviceInfo)x.DeviceInfo).Channel)];
        CollectionAssert.AreEqual(new[] { "WS281X:address:127.0.0.1:1", "WS281X:address:127.0.0.1:3" }, devices.Select(x => x.Id.ToString()).ToArray());
        CollectionAssert.AreEqual(new[] { 2, 3 }, devices.Select(x => x.Leds.Count).ToArray());
        Assert.AreEqual("NodeMCU", devices[0].DeviceInfo.Manufacturer);
        Assert.AreEqual("WS2812 WLAN", devices[0].DeviceInfo.Model);
        Assert.AreEqual(1, node.ResetCount);
        CollectionAssert.AreEqual(new[] { node.Port }, node.EnabledUdpPorts.ToArray());

        // the first packet opens the flow, the ones after are told apart by their color
        SetColors(surface, devices[1], Rgb(1, 0, 0));
        await node.ReceiveAsync(_ => true);

        SetColors(surface, devices[1], Rgb(0, 0, 1), 2, Rgb(0, 1, 0));
        byte[] second = await node.ReceiveAsync(x => (x[1] == 3) && (x[2..5] is [0, 0, 255]));
        CollectionAssert.AreEqual(new byte[] { 0, 0, 255, 0, 0, 255, 0, 255, 0 }, second[2..]);

        SetColors(surface, devices[1], Rgb(0, 1, 0));
        byte[] third = await node.ReceiveAsync(x => (x[1] == 3) && (x[2..5] is [0, 255, 0]));
        Assert.AreEqual(second[0] + 1, third[0]);
    }

    [TestMethod]
    public async Task TheColorsAreSentThroughHttp()
    {
        using TestNodeMCU node = new() { LedCounts = [2] };
        FakeTimeProvider time = new();
        await using WS281XDeviceProvider provider = Provider(Options(time, new NodeMCUWS281XDeviceDefinition(HOST, NodeMCUUpdateMode.Http)), new TestSerialPorts(), node);
        await using RGBSurface surface = new();
        await surface.AddProviderAsync(provider);

        SetColors(surface, provider.Devices.Single(), Rgb(1, 0, 0), 1, Rgb(0, 1, 0));
        await WaitUntilAsync(() => !node.HttpUpdates.IsEmpty, time, TimeSpan.Zero);

        (byte[] packet, string contentType) = node.HttpUpdates.Single();
        CollectionAssert.AreEqual(new byte[] { 1, 255, 0, 0, 0, 255, 0 }, packet[1..]);
        Assert.AreEqual("text/plain", contentType);
        Assert.IsEmpty(node.EnabledUdpPorts);
    }

    [TestMethod]
    public async Task ANodeMCUThatComesBackIsSetUpAgain()
    {
        using TestNodeMCU node = new();
        FakeTimeProvider time = new();
        await using WS281XDeviceProvider provider = Provider(Options(time, new NodeMCUWS281XDeviceDefinition(HOST) { Port = node.Port }), new TestSerialPorts(), node);

        IRGBDevice device = (await provider.StartAsync()).Devices.Single();

        node.IsReachable = false;
        await WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Disconnected, time, POLL_INTERVAL);

        node.IsReachable = true;
        await WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Connected, time, POLL_INTERVAL);

        // UDP is enabled again in case it restarted, the reset is only needed once
        Assert.HasCount(2, node.EnabledUdpPorts);
        Assert.AreEqual(1, node.ResetCount);

        // the LEDs are switched off when the provider stops
        await provider.StopAsync();
        Assert.AreEqual(2, node.ResetCount);
    }

    #endregion
}
