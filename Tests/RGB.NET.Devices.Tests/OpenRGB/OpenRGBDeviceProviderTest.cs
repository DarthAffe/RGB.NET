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

    private static TestController Mouse() => TestController.Create(6, "Vendor Mouse", "HID: /dev/hidraw2", "", true, new TestZone("Body", 2));

    private static OpenRGBDeviceProviderOptions Options(params TestOpenRGBServer[] servers)
        => new()
           {
               Servers = [.. servers.Select(x => new OpenRGBServerDefinition("127.0.0.1", x.Port))],
               SessionRetry = { InitialDelay = TimeSpan.FromMilliseconds(50), MaxDelay = TimeSpan.FromMilliseconds(50) },
               Watch = { Debounce = TimeSpan.Zero }
           };

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        DateTime end = DateTime.UtcNow + WAIT_TIMEOUT;
        while (!condition())
        {
            if (DateTime.UtcNow > end) throw new AssertFailedException("The condition was not met in time.");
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
        static void AssertSkipped(string property, params OpenRGBServerDefinition[] servers)
        {
            OpenRGBDeviceProviderOptions options = new() { Servers = [.. servers] };

            OptionsProblem problem = options.GetProblems().Single();
            Assert.AreSame(servers[^1], problem.Definition, problem.Message);
            Assert.AreEqual(property, problem.Property, problem.Message);

            using OpenRGBDeviceProvider provider = new(options);
        }

        Assert.ThrowsExactly<ArgumentException>(() => new OpenRGBDeviceProvider(new OpenRGBDeviceProviderOptions { ConnectTimeout = TimeSpan.Zero }));
        Assert.ThrowsExactly<ArgumentException>(() => new OpenRGBDeviceProvider(new OpenRGBDeviceProviderOptions { RequestTimeout = TimeSpan.FromSeconds(-1) }));
        Assert.ThrowsExactly<ArgumentException>(() => new OpenRGBDeviceProvider(new OpenRGBDeviceProviderOptions { HeartbeatInterval = TimeSpan.Zero }));
        Assert.ThrowsExactly<ArgumentException>(() => new OpenRGBDeviceProvider(new OpenRGBDeviceProviderOptions { Name = "Open:RGB" }));
        Assert.ThrowsExactly<ArgumentException>(() => new OpenRGBDeviceProvider(new OpenRGBDeviceProviderOptions { Servers = null! }));
        Assert.ThrowsExactly<ArgumentException>(() => new OpenRGBDeviceProvider(new OpenRGBDeviceProviderOptions { Servers = [null!] }));

        AssertSkipped(nameof(OpenRGBServerDefinition.Host), new OpenRGBServerDefinition(" "));
        AssertSkipped(nameof(OpenRGBServerDefinition.Port), new OpenRGBServerDefinition("192.168.0.42", 0));
        AssertSkipped(nameof(OpenRGBServerDefinition.Port), new OpenRGBServerDefinition("192.168.0.42", 65536));
        AssertSkipped(nameof(OpenRGBServerDefinition.Key), new OpenRGBServerDefinition("192.168.0.42", key: " "));
        AssertSkipped(nameof(OpenRGBServerDefinition.Key), new OpenRGBServerDefinition("192.168.0.42", key: "desk\n"));
        AssertSkipped(nameof(OpenRGBServerDefinition.Key), new OpenRGBServerDefinition("192.168.0.42"), new OpenRGBServerDefinition("192.168.0.43", key: "192.168.0.42:6742"));
    }

    [TestMethod]
    public void WithoutServersTheLocalServerIsUsed()
    {
        OpenRGBServerDefinition server = new OpenRGBDeviceProviderOptions().GetServers().Single();

        Assert.AreEqual("127.0.0.1", server.Host);
        Assert.AreEqual(OpenRGBDeviceProviderOptions.DEFAULT_PORT, server.Port);
        Assert.AreEqual("127.0.0.1:6742", server.Key);
    }

    [TestMethod]
    public async Task IfAllServersAreSkippedTheLocalServerIsNotUsed()
    {
        await using OpenRGBDeviceProvider provider = new(new OpenRGBDeviceProviderOptions { Servers = [new OpenRGBServerDefinition("127.0.0.1", 0)] });

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        Assert.IsEmpty(result.Devices);
        Assert.AreEqual(ProviderProblemKind.InvalidConfiguration, result.Problems.Single().Kind);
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
        await using OpenRGBDeviceProvider provider = new(Options(server));

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        string serverKey = $"127.0.0.1:{server.Port}";
        CollectionAssert.AreEquivalent(new[] { $"server:{serverKey}/location:HID: /dev/hidraw1/serial:KB1", $"server:{serverKey}/location:I2C: 0x71/zone:0", $"server:{serverKey}/location:I2C: 0x71/zone:1" },
                                       result.Devices.Select(x => x.Id.HardwareKey).ToArray());

        IRGBDevice keyboard = result.Devices.Single(x => x.DeviceInfo.DeviceType == RGBDeviceType.Keyboard);
        Assert.AreEqual("Vendor Keyboard", keyboard.DeviceInfo.DeviceName);
        Assert.AreEqual("HID: /dev/hidraw1", ((OpenRGBDeviceInfo)keyboard.DeviceInfo).Location);
        Assert.AreEqual(serverKey, ((OpenRGBDeviceInfo)keyboard.DeviceInfo).ServerKey);
        Assert.HasCount(3, keyboard.Leds);

        Assert.AreEqual("RGB.NET\0", System.Text.Encoding.UTF8.GetString(server.Packets.Single(x => x.Command == TestOpenRGBServer.SET_CLIENT_NAME).Data));

        // The keyboard is switched to its direct mode, the mainboard already is in it and the fan has none.
        // The mode has no reply, the server might not have read it yet.
        await server.WaitForPacketAsync(x => x.Command == TestOpenRGBServer.UPDATE_MODE);
        TestOpenRGBServer.Packet mode = server.Packets.Single(x => x.Command == TestOpenRGBServer.UPDATE_MODE);
        Assert.AreEqual(0u, mode.DeviceIndex);
        CollectionAssert.AreEqual(Keyboard().SerializeMode(1, 4), mode.Data.AsSpan(8).ToArray());
        Assert.AreEqual(1, BitConverter.ToInt32(mode.Data, 4));
        Assert.AreEqual(mode.Data.Length, BitConverter.ToInt32(mode.Data, 0));

        Assert.IsEmpty(server.Violations);
    }

    [TestMethod]
    public async Task ControlCharactersOfAControllerDoNotAffectTheOthers()
    {
        TestController nameless = Mouse() with { Location = "", Serial = "\u0002", Name = "Vendor\u0001 Mouse" };
        await using TestOpenRGBServer server = new() { Controllers = [Mouse() with { Serial = "\u0001\u007FM" }, nameless, Keyboard()] };
        TestLogger logger = new();
        await using OpenRGBDeviceProvider provider = new(Options(server), logger);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        string serverKey = $"127.0.0.1:{server.Port}";
        CollectionAssert.AreEquivalent(new[] { $"server:{serverKey}/location:HID: /dev/hidraw2", $"server:{serverKey}/name:Vendor Mouse", $"server:{serverKey}/location:HID: /dev/hidraw1/serial:KB1" },
                                       result.Devices.Select(x => x.Id.HardwareKey).ToArray());
        Assert.AreEqual(1, server.ConnectionCount);

        // The value is readable in the log, and only logged once
        await server.SendDeviceListUpdatedAsync();
        await WaitUntilAsync(() => server.Packets.Count(x => x.Command == TestOpenRGBServer.REQUEST_CONTROLLER_DATA) >= 6);
        await provider.StopAsync();
        Assert.AreEqual(2, logger.Count(7010));
        Assert.IsTrue(logger.Entries.Any(x => (x.EventId == 7010) && x.Message.Contains(@"serial: '\u0001\u007FM'")));
    }

    [TestMethod]
    public async Task DevicesWithoutDirectModeCanBeIncluded()
    {
        await using TestOpenRGBServer server = new() { Controllers = [Fan()] };
        OpenRGBDeviceProviderOptions options = Options(server);
        options.IncludeDevicesWithoutDirectMode = true;
        await using OpenRGBDeviceProvider provider = new(options);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(RGBDeviceType.Cooler, result.Devices.Single().DeviceInfo.DeviceType);
        Assert.IsFalse(server.Packets.Any(x => x.Command == TestOpenRGBServer.UPDATE_MODE));
    }

    [TestMethod]
    public async Task TheLedsOfAControllerAreSentTogether()
    {
        await using TestOpenRGBServer server = new() { Controllers = [Keyboard(), Mainboard()] };
        await using OpenRGBDeviceProvider provider = new(Options(server));
        await using RGBSurface surface = TestSurface.Create();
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
    public async Task ZonesWithoutADeviceKeepTheirColors()
    {
        TestController board = Mainboard() with { Colors = [9, 9, 9, 0, 9, 9, 9, 0, 1, 2, 3, 0, 4, 5, 6, 0] };
        await using TestOpenRGBServer server = new() { Controllers = [board] };
        OpenRGBDeviceProviderOptions options = Options(server);
        options.DeviceFilter = x => x.Model != "Board Header 2";
        await using OpenRGBDeviceProvider provider = new(options);
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);

        SetColor(surface, provider.Devices.Single(), Rgb(1, 0, 0));
        TestOpenRGBServer.Packet packet = await server.WaitForPacketAsync(x => (x.Command == TestOpenRGBServer.UPDATE_LEDS) && (x.Data[6] == 255));
        CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 0, 255, 0, 0, 0, 1, 2, 3, 0, 4, 5, 6, 0 }, packet.Data.AsSpan(6).ToArray());

        // Changed by someone else, the colors of the device stay the ones of the last frame
        server.Controllers = [board with { Colors = [9, 9, 9, 0, 9, 9, 9, 0, 7, 7, 7, 0, 8, 8, 8, 0] }];
        await server.SendDeviceListUpdatedAsync();
        packet = await server.WaitForPacketAsync(x => (x.Command == TestOpenRGBServer.UPDATE_LEDS) && (x.Data[^4] == 8));
        CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 0, 255, 0, 0, 0, 7, 7, 7, 0, 8, 8, 8, 0 }, packet.Data.AsSpan(6).ToArray());
    }

    [TestMethod]
    public async Task ARescanWhileTheControllersAreReadKeepsTheConnection()
    {
        await using TestOpenRGBServer server = new() { Controllers = [Keyboard()] };
        await using OpenRGBDeviceProvider provider = new(Options(server));
        await provider.StartAsync();
        IRGBDevice keyboard = provider.Devices.Single();
        ConcurrentQueue<ProviderState> states = new();
        provider.StateChanged += (_, args) => states.Enqueue(args.NewState);

        TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        server.ControllerDataGate = gate.Task;
        provider.RequestRescan();
        await WaitUntilAsync(() => server.Packets.Count(x => x.Command == TestOpenRGBServer.REQUEST_CONTROLLER_DATA) == 2);

        server.Controllers = [Keyboard(), Mouse()];
        provider.RequestRescan();
        await Task.Delay(50);
        gate.SetResult();
        await WaitUntilAsync(() => provider.Devices.Length == 2);

        Assert.AreSame(keyboard, provider.Devices[0]);
        Assert.AreEqual(DeviceConnectionState.Connected, keyboard.ConnectionState);
        Assert.AreEqual(1, server.ConnectionCount);
        Assert.IsEmpty(states);
        Assert.IsEmpty(server.Violations);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task AControllerRemovedWhileTheControllersAreReadKeepsTheConnection(bool isReported)
    {
        await using TestOpenRGBServer server = new() { Controllers = [Keyboard(), Mouse()] };
        OpenRGBDeviceProviderOptions options = Options(server);
        // Without a report only the missing answer shows it
        options.RequestTimeout = isReported ? TimeSpan.FromSeconds(30) : TimeSpan.FromMilliseconds(500);
        await using OpenRGBDeviceProvider provider = new(options);
        await provider.StartAsync();
        IRGBDevice keyboard = provider.Devices.Single(x => x.DeviceInfo.DeviceType == RGBDeviceType.Keyboard);
        IRGBDevice mouse = provider.Devices.Single(x => x.DeviceInfo.DeviceType == RGBDeviceType.Mouse);
        ConcurrentQueue<ProviderState> states = new();
        provider.StateChanged += (_, args) => states.Enqueue(args.NewState);

        TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        server.ControllerDataGate = gate.Task;
        provider.RequestRescan();
        await WaitUntilAsync(() => server.Packets.Count(x => x.Command == TestOpenRGBServer.REQUEST_CONTROLLER_DATA) == 3);

        // The count still included the mouse
        server.Controllers = [Keyboard()];
        if (isReported)
            await server.SendDeviceListUpdatedAsync();
        gate.SetResult();
        await WaitUntilAsync(() => mouse.ConnectionState == DeviceConnectionState.Disconnected);

        Assert.AreEqual(DeviceConnectionState.Connected, keyboard.ConnectionState);
        Assert.AreEqual(1, server.ConnectionCount);
        Assert.IsEmpty(states);
        Assert.IsEmpty(server.Violations);
    }

    [TestMethod]
    public async Task ABurstOfDeviceListsIsReadOnlyAFewTimes()
    {
        await using TestOpenRGBServer server = new() { Controllers = [Keyboard()] };
        await using OpenRGBDeviceProvider provider = new(Options(server));
        await provider.StartAsync();

        TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        server.ControllerDataGate = gate.Task;
        server.Controllers = [Keyboard(), Mouse()];
        for (int i = 0; i < 50; i++)
            await server.SendDeviceListUpdatedAsync();

        gate.SetResult();
        await WaitUntilAsync(() => provider.Devices.Length == 2);
        await Task.Delay(100);

        Assert.IsLessThan(20, server.Packets.Count(x => x.Command == TestOpenRGBServer.REQUEST_CONTROLLER_COUNT));
        Assert.AreEqual(1, server.ConnectionCount);
        Assert.IsEmpty(server.Violations);
    }

    [TestMethod]
    public async Task ANewDeviceListIsLoadedRightAway()
    {
        await using TestOpenRGBServer server = new() { Controllers = [Keyboard()] };
        await using OpenRGBDeviceProvider provider = new(Options(server));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);
        IRGBDevice keyboard = provider.Devices.Single();

        // The new controller moves the keyboard to index 1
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
        OpenRGBDeviceProviderOptions options = Options(server);
        options.Watch.Enabled = false;
        await using OpenRGBDeviceProvider provider = new(options);
        await using RGBSurface surface = TestSurface.Create();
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
    public async Task WithoutAServerTheProviderIsUnavailable()
    {
        await using TestOpenRGBServer server = new();
        server.Stop();
        OpenRGBDeviceProviderOptions options = Options(server);
        options.SessionRetry.Enabled = false;
        await using OpenRGBDeviceProvider provider = new(options);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Unavailable, result.State);
        Assert.AreEqual(ProviderProblemKind.ServiceUnavailable, result.Problems.Single().Kind);
    }

    [TestMethod]
    public async Task AServerThatDoesNotAnswerTimesOut()
    {
        await using TestOpenRGBServer server = new() { Controllers = [Keyboard()], IgnoresControllerData = true };
        OpenRGBDeviceProviderOptions options = Options(server);
        options.RequestTimeout = TimeSpan.FromMilliseconds(200);
        options.SessionRetry.Enabled = false;
        await using OpenRGBDeviceProvider provider = new(options);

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
        OpenRGBDeviceProviderOptions options = Options(server);
        options.RequestTimeout = TimeSpan.FromMilliseconds(300);
        await using OpenRGBDeviceProvider provider = new(options);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        Assert.AreEqual(serverVersion >= 1 ? "Vendor" : "OpenRGB", result.Devices.Single().DeviceInfo.Manufacturer);
        Assert.AreEqual(4u, BitConverter.ToUInt32(server.Packets.First(x => x.Command == TestOpenRGBServer.REQUEST_PROTOCOL_VERSION).Data));
        Assert.IsEmpty(server.Violations);
    }

    [TestMethod]
    public async Task TheKeyOfTheServerIsPartOfTheIds()
    {
        await using TestOpenRGBServer server = new() { Controllers = [Keyboard()] };
        OpenRGBDeviceProviderOptions options = Options();
        options.Servers = [new OpenRGBServerDefinition("127.0.0.1", server.Port, "desk")];
        await using OpenRGBDeviceProvider provider = new(options);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(new DeviceId("OpenRGB", "server:desk/location:HID: /dev/hidraw1/serial:KB1"), result.Devices.Single().Id);
    }

    [TestMethod]
    public async Task TheDevicesOfSeveralServersAreLoaded()
    {
        await using TestOpenRGBServer first = new() { Controllers = [Keyboard()] };
        await using TestOpenRGBServer second = new() { Controllers = [Keyboard(), Mouse()] };
        await using OpenRGBDeviceProvider provider = new(Options(first, second));
        await using RGBSurface surface = TestSurface.Create();

        ProviderStartResult result = await surface.AddProviderAsync(provider);

        Assert.AreEqual(ProviderState.Ready, result.State);
        Assert.HasCount(3, result.Devices);
        Assert.HasCount(2, result.Devices.Where(x => x.DeviceInfo.DeviceType == RGBDeviceType.Keyboard).Select(x => x.Id).Distinct());

        // Each server only gets the colors of its own devices
        IRGBDevice mouse = result.Devices.Single(x => x.DeviceInfo.DeviceType == RGBDeviceType.Mouse);
        SetColor(surface, mouse, Rgb(1, 0, 0));
        await second.WaitForPacketAsync(x => (x.Command == TestOpenRGBServer.UPDATE_LEDS) && (x.DeviceIndex == 1) && (x.Data[6] == 255));

        Assert.IsFalse(first.Packets.Any(x => (x.Command == TestOpenRGBServer.UPDATE_LEDS) && (x.Data[6] == 255)));
        Assert.IsEmpty(first.Violations);
        Assert.IsEmpty(second.Violations);
    }

    [TestMethod]
    public async Task ALostServerOnlyDisconnectsItsOwnDevices()
    {
        await using TestOpenRGBServer first = new() { Controllers = [Keyboard()] };
        await using TestOpenRGBServer second = new() { Controllers = [Mouse()] };
        await using OpenRGBDeviceProvider provider = new(Options(first, second));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);

        ConcurrentQueue<ProviderState> states = new();
        provider.StateChanged += (_, args) => states.Enqueue(args.NewState);

        IRGBDevice keyboard = provider.Devices.Single(x => x.DeviceInfo.DeviceType == RGBDeviceType.Keyboard);
        IRGBDevice mouse = provider.Devices.Single(x => x.DeviceInfo.DeviceType == RGBDeviceType.Mouse);
        await second.WaitForPacketAsync(x => x.Command == TestOpenRGBServer.UPDATE_MODE);
        Assert.AreEqual(1, second.Packets.Count(x => x.Command == TestOpenRGBServer.UPDATE_MODE));

        second.IsDown = true;
        second.DropConnections();
        await WaitUntilAsync(() => mouse.ConnectionState == DeviceConnectionState.Disconnected);

        Assert.AreEqual(DeviceConnectionState.Connected, keyboard.ConnectionState);
        SetColor(surface, keyboard, Rgb(0, 0, 1));
        await first.WaitForPacketAsync(x => (x.Command == TestOpenRGBServer.UPDATE_LEDS) && (x.Data[8] == 255));

        // It is connected again on its own and switched to the direct mode again
        second.IsDown = false;
        await WaitUntilAsync(() => mouse.ConnectionState == DeviceConnectionState.Connected);

        Assert.AreSame(mouse, provider.Devices.Single(x => x.DeviceInfo.DeviceType == RGBDeviceType.Mouse));
        await WaitUntilAsync(() => second.Packets.Count(x => x.Command == TestOpenRGBServer.UPDATE_MODE) >= 2);
        Assert.AreEqual(2, second.Packets.Count(x => x.Command == TestOpenRGBServer.UPDATE_MODE));
        Assert.AreEqual(1, first.ConnectionCount);
        Assert.IsEmpty(states);

        SetColor(surface, mouse, Rgb(0, 1, 0));
        await second.WaitForPacketAsync(x => (x.Command == TestOpenRGBServer.UPDATE_LEDS) && (x.Data[7] == 255));
    }

    [TestMethod]
    public async Task AServerThatIsDownAtTheStartIsConnectedLater()
    {
        await using TestOpenRGBServer first = new() { Controllers = [Keyboard()] };
        await using TestOpenRGBServer second = new() { Controllers = [Mouse()], IsDown = true };
        await using OpenRGBDeviceProvider provider = new(Options(first, second));

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        Assert.AreEqual(RGBDeviceType.Keyboard, result.Devices.Single().DeviceInfo.DeviceType);

        second.IsDown = false;
        await WaitUntilAsync(() => provider.Devices.Any(x => x.DeviceInfo.DeviceType == RGBDeviceType.Mouse));
    }

    [TestMethod]
    public async Task TheSessionIsLostWithTheLastServer()
    {
        await using TestOpenRGBServer first = new() { Controllers = [Keyboard()] };
        await using TestOpenRGBServer second = new() { Controllers = [Mouse()] };
        await using OpenRGBDeviceProvider provider = new(Options(first, second));
        await provider.StartAsync();

        ConcurrentQueue<ProviderState> states = new();
        provider.StateChanged += (_, args) => states.Enqueue(args.NewState);

        first.IsDown = true;
        second.IsDown = true;
        first.DropConnections();
        second.DropConnections();
        await WaitUntilAsync(() => states.Contains(ProviderState.Lost));

        first.IsDown = false;
        second.IsDown = false;
        await WaitUntilAsync(() => (provider.State == ProviderState.Ready) && provider.Devices.All(x => x.ConnectionState == DeviceConnectionState.Connected));

        Assert.HasCount(2, provider.Devices);
    }

    [TestMethod]
    public async Task TheColorsAreSentAgainWithTheHeartbeat()
    {
        await using TestOpenRGBServer server = new() { Controllers = [Keyboard()] };
        OpenRGBDeviceProviderOptions options = Options(server);
        options.HeartbeatInterval = TimeSpan.FromMilliseconds(50);
        await using OpenRGBDeviceProvider provider = new(options);
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);

        SetColor(surface, provider.Devices.Single(), Rgb(1, 0, 0));

        await WaitUntilAsync(() => server.Packets.Count(x => (x.Command == TestOpenRGBServer.UPDATE_LEDS) && (x.Data[6] == 255)) >= 3);
    }

    [TestMethod]
    public async Task ResumingActivatesTheDirectModeAgain()
    {
        await using TestOpenRGBServer server = new() { Controllers = [Keyboard()] };
        await using OpenRGBDeviceProvider provider = new(Options(server));
        await provider.StartAsync();

        await server.WaitForPacketAsync(x => x.Command == TestOpenRGBServer.UPDATE_MODE);
        Assert.AreEqual(1, server.Packets.Count(x => x.Command == TestOpenRGBServer.UPDATE_MODE));

        // The server still reports the direct mode, the device might have lost it while asleep
        await provider.ResumeControlAsync();
        await WaitUntilAsync(() => server.Packets.Count(x => x.Command == TestOpenRGBServer.UPDATE_MODE) == 2);

        Assert.IsEmpty(server.Violations);
    }

    #endregion
}
