using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.OpenRGB;

namespace RGB.NET.Devices.Tests.OpenRGB;

[TestClass]
public class OpenRGBDeviceProviderTest
{
    #region Constants

    private static readonly TimeSpan WAIT_TIMEOUT = TimeSpan.FromSeconds(5);

    #endregion

    #region Helper

    private static TestController Keyboard() => TestController.Create(5, "Vendor Keyboard", "HID: /dev/hidraw1", "KB1", true, new TestZone("Keys", 3));

    private static TestController Mainboard()
        => TestController.Create(0, "Vendor Board", "I2C: 0x71", "", true, new TestZone("Header 1", 2), new TestZone("Header 2", 2)) with { ActiveMode = 1 };

    private static TestController Fan() => TestController.Create(3, "Vendor Fan", "HID: /dev/hidraw5", "", false, new TestZone("Ring", 4));

    private static OpenRGBDeviceProviderOptions Options()
        => new()
           {
               SessionRetry = { InitialDelay = TimeSpan.FromMilliseconds(50), MaxDelay = TimeSpan.FromMilliseconds(50) },
               Watch = { Debounce = TimeSpan.Zero }
           };

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        DateTime end = DateTime.UtcNow + WAIT_TIMEOUT;
        while (!condition())
        {
            if (DateTime.UtcNow > end) throw new AssertFailedException("The condition wasn't met in time.");
            await Task.Delay(10);
        }
    }

    private static Color Rgb(float r, float g, float b) => new(1, r, g, b);

    private static void SetColor(RGBSurface surface, IRGBDevice device, Color color)
    {
        device.Submit([.. Enumerable.Repeat(color, device.Leds.Count)]);
        surface.Update();
    }

    #endregion

    #region Tests

    [TestMethod]
    public void TheOptionsAreValidated()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new OpenRGBDeviceProvider(new OpenRGBDeviceProviderOptions { Host = " " }));
        Assert.ThrowsExactly<ArgumentException>(() => new OpenRGBDeviceProvider(new OpenRGBDeviceProviderOptions { Port = 0 }));
        Assert.ThrowsExactly<ArgumentException>(() => new OpenRGBDeviceProvider(new OpenRGBDeviceProviderOptions { Port = 65536 }));
        Assert.ThrowsExactly<ArgumentException>(() => new OpenRGBDeviceProvider(new OpenRGBDeviceProviderOptions { ConnectTimeout = TimeSpan.Zero }));
        Assert.ThrowsExactly<ArgumentException>(() => new OpenRGBDeviceProvider(new OpenRGBDeviceProviderOptions { RequestTimeout = TimeSpan.FromSeconds(-1) }));
        Assert.ThrowsExactly<ArgumentException>(() => new OpenRGBDeviceProvider(new OpenRGBDeviceProviderOptions { Name = "Open:RGB" }));
    }

    [TestMethod]
    public void TheNameIsTheProviderOfTheIds()
    {
        using OpenRGBDeviceProvider provider = new();
        using OpenRGBDeviceProvider other = new(new OpenRGBDeviceProviderOptions { Name = "OpenRGB-Livingroom" });

        Assert.AreEqual("OpenRGB", provider.Name);
        Assert.AreEqual("OpenRGB-Livingroom", other.Name);
    }

    [TestMethod]
    public async Task TheDevicesOfTheServerAreLoaded()
    {
        await using TestOpenRGBServer server = new() { Controllers = [Keyboard(), Fan(), Mainboard()] };
        await using OpenRGBDeviceProvider provider = new(Options(), null, server.ConnectAsync);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        CollectionAssert.AreEquivalent(new[] { "location:HID: /dev/hidraw1/serial:KB1", "location:I2C: 0x71/zone:0", "location:I2C: 0x71/zone:1" },
                                       result.Devices.Select(x => x.Id.HardwareKey).ToArray());

        IRGBDevice keyboard = result.Devices.Single(x => x.DeviceInfo.DeviceType == RGBDeviceType.Keyboard);
        Assert.AreEqual("Vendor Keyboard", keyboard.DeviceInfo.DeviceName);
        Assert.AreEqual("HID: /dev/hidraw1", ((OpenRGBDeviceInfo)keyboard.DeviceInfo).Location);
        Assert.HasCount(3, keyboard.Leds);

        Assert.AreEqual("RGB.NET\0", System.Text.Encoding.UTF8.GetString(server.Packets.Single(x => x.Command == TestOpenRGBServer.SET_CLIENT_NAME).Data));

        // the keyboard is switched to its direct mode, the mainboard already is in it and the fan has none
        TestOpenRGBServer.Packet mode = server.Packets.Single(x => x.Command == TestOpenRGBServer.UPDATE_MODE);
        Assert.AreEqual(0u, mode.DeviceIndex);
        CollectionAssert.AreEqual(Keyboard().SerializeMode(1, 4), mode.Data.AsSpan(8).ToArray());
        Assert.AreEqual(1, BitConverter.ToInt32(mode.Data, 4));
        Assert.AreEqual(mode.Data.Length, BitConverter.ToInt32(mode.Data, 0));

        Assert.IsEmpty(server.Violations);
    }

    [TestMethod]
    public async Task DevicesWithoutDirectModeCanBeIncluded()
    {
        await using TestOpenRGBServer server = new() { Controllers = [Fan()] };
        OpenRGBDeviceProviderOptions options = Options();
        options.IncludeDevicesWithoutDirectMode = true;
        await using OpenRGBDeviceProvider provider = new(options, null, server.ConnectAsync);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(RGBDeviceType.Cooler, result.Devices.Single().DeviceInfo.DeviceType);
        Assert.IsFalse(server.Packets.Any(x => x.Command == TestOpenRGBServer.UPDATE_MODE));
    }

    [TestMethod]
    public async Task TheLedsOfAControllerAreSentTogether()
    {
        await using TestOpenRGBServer server = new() { Controllers = [Keyboard(), Mainboard()] };
        await using OpenRGBDeviceProvider provider = new(Options(), null, server.ConnectAsync);
        await using RGBSurface surface = new();
        await surface.AddProviderAsync(provider);

        IRGBDevice[] zones = [.. provider.Devices.Where(x => x.DeviceInfo.DeviceType == RGBDeviceType.Mainboard).OrderBy(x => x.Id.HardwareKey)];
        zones[0].Submit([Rgb(1, 0, 0), Rgb(0, 1, 0)]);
        zones[1].Submit([Rgb(0, 0, 1), Rgb(1, 1, 1)]);
        surface.Update();

        TestOpenRGBServer.Packet packet = await server.WaitForPacketAsync(x => (x.Command == TestOpenRGBServer.UPDATE_LEDS) && (x.DeviceIndex == 1) && (x.Data[^4] == 255));

        Assert.AreEqual(6 + (4 * 4), BitConverter.ToInt32(packet.Data, 0));
        Assert.AreEqual(4, BitConverter.ToUInt16(packet.Data, 4));
        CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 0 }, packet.GetColor(0));
        CollectionAssert.AreEqual(new byte[] { 0, 255, 0, 0 }, packet.GetColor(1));
        CollectionAssert.AreEqual(new byte[] { 0, 0, 255, 0 }, packet.GetColor(2));
        CollectionAssert.AreEqual(new byte[] { 255, 255, 255, 0 }, packet.GetColor(3));
    }

    [TestMethod]
    public async Task ANewDeviceListIsLoadedRightAway()
    {
        await using TestOpenRGBServer server = new() { Controllers = [Keyboard()] };
        await using OpenRGBDeviceProvider provider = new(Options(), null, server.ConnectAsync);
        await using RGBSurface surface = new();
        await surface.AddProviderAsync(provider);
        IRGBDevice keyboard = provider.Devices.Single();

        // the new controller moves the keyboard to index 1
        server.Controllers = [TestController.Create(6, "Vendor Mouse", "HID: /dev/hidraw2", "", true, new TestZone("Body", 2)), Keyboard()];
        await server.SendDeviceListUpdatedAsync();
        await WaitUntilAsync(() => provider.Devices.Length == 2);

        Assert.AreSame(keyboard, provider.Devices.Single(x => x.DeviceInfo.DeviceType == RGBDeviceType.Keyboard));

        SetColor(surface, keyboard, Rgb(1, 0, 0));
        await server.WaitForPacketAsync(x => (x.Command == TestOpenRGBServer.UPDATE_LEDS) && (x.DeviceIndex == 1) && (x.Data[6] == 255));

        server.Controllers = [Keyboard()];
        await server.SendDeviceListUpdatedAsync();
        await WaitUntilAsync(() => provider.Devices.Single(x => x.DeviceInfo.DeviceType == RGBDeviceType.Mouse).ConnectionState == DeviceConnectionState.Disconnected);

        SetColor(surface, keyboard, Rgb(0, 1, 0));
        await server.WaitForPacketAsync(x => (x.Command == TestOpenRGBServer.UPDATE_LEDS) && (x.DeviceIndex == 0) && (x.Data[7] == 255));

        Assert.IsEmpty(server.Violations);
    }

    [TestMethod]
    public async Task WithoutWatchingTheIndicesStillFollowTheServer()
    {
        await using TestOpenRGBServer server = new() { Controllers = [Keyboard()] };
        OpenRGBDeviceProviderOptions options = Options();
        options.Watch.Enabled = false;
        await using OpenRGBDeviceProvider provider = new(options, null, server.ConnectAsync);
        await using RGBSurface surface = new();
        await surface.AddProviderAsync(provider);
        IRGBDevice keyboard = provider.Devices.Single();

        server.Controllers = [TestController.Create(6, "Vendor Mouse", "HID: /dev/hidraw2", "", true, new TestZone("Body", 2)), Keyboard()];
        await server.SendDeviceListUpdatedAsync();
        await WaitUntilAsync(() => server.Packets.Count(x => x.Command == TestOpenRGBServer.REQUEST_CONTROLLER_COUNT) == 2);

        SetColor(surface, keyboard, Rgb(1, 0, 0));
        await server.WaitForPacketAsync(x => (x.Command == TestOpenRGBServer.UPDATE_LEDS) && (x.DeviceIndex == 1) && (x.Data[6] == 255));

        Assert.AreSame(keyboard, provider.Devices.Single());
    }

    [TestMethod]
    public async Task ADroppedConnectionIsConnectedAgain()
    {
        await using TestOpenRGBServer server = new() { Controllers = [Keyboard()] };
        await using OpenRGBDeviceProvider provider = new(Options(), null, server.ConnectAsync);
        ConcurrentQueue<ProviderState> states = new();
        provider.StateChanged += (_, args) => states.Enqueue(args.NewState);
        await using RGBSurface surface = new();
        await surface.AddProviderAsync(provider);
        IRGBDevice keyboard = provider.Devices.Single();

        server.DropConnections();
        await WaitUntilAsync(() => states.Contains(ProviderState.Lost) && (provider.State == ProviderState.Ready) && (keyboard.ConnectionState == DeviceConnectionState.Connected));

        Assert.AreEqual(2, server.ConnectionCount);
        Assert.AreSame(keyboard, provider.Devices.Single());

        // a rebound device sends all its LEDs again
        SetColor(surface, keyboard, Rgb(0, 0, 1));
        await server.WaitForPacketAsync(x => (x.Command == TestOpenRGBServer.UPDATE_LEDS) && (x.Data[8] == 255));
    }

    [TestMethod]
    public async Task WithoutAServerTheProviderIsUnavailable()
    {
        await using TestOpenRGBServer server = new() { IsRunning = false };
        OpenRGBDeviceProviderOptions options = Options();
        options.SessionRetry.Enabled = false;
        await using OpenRGBDeviceProvider provider = new(options, null, server.ConnectAsync);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Unavailable, result.State);
        Assert.AreEqual(ProviderProblemKind.ServiceUnavailable, result.Problems.Single().Kind);
    }

    [TestMethod]
    public async Task AServerThatDoesNotAnswerTimesOut()
    {
        await using TestOpenRGBServer server = new() { Controllers = [Keyboard()], IgnoresControllerData = true };
        OpenRGBDeviceProviderOptions options = Options();
        options.RequestTimeout = TimeSpan.FromMilliseconds(200);
        options.SessionRetry.Enabled = false;
        await using OpenRGBDeviceProvider provider = new(options, null, server.ConnectAsync);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Unavailable, result.State);
        Assert.AreEqual(ProviderProblemKind.Timeout, result.Problems.Single().Kind);
    }

    [TestMethod]
    [DataRow(0u)]
    [DataRow(3u)]
    [DataRow(5u)]
    public async Task TheProtocolVersionIsNegotiated(uint serverVersion)
    {
        await using TestOpenRGBServer server = new() { Controllers = [Keyboard()], ProtocolVersion = serverVersion };
        OpenRGBDeviceProviderOptions options = Options();
        options.RequestTimeout = TimeSpan.FromMilliseconds(300);
        await using OpenRGBDeviceProvider provider = new(options, null, server.ConnectAsync);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        Assert.AreEqual(serverVersion >= 1 ? "Vendor" : "OpenRGB", result.Devices.Single().DeviceInfo.Manufacturer);
        Assert.AreEqual(4u, BitConverter.ToUInt32(server.Packets.First(x => x.Command == TestOpenRGBServer.REQUEST_PROTOCOL_VERSION).Data));
        Assert.IsEmpty(server.Violations);
    }

    #endregion
}
