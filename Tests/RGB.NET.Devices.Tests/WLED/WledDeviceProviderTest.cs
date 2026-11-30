using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.WLED;

namespace RGB.NET.Devices.Tests.WLED;

[TestClass]
public class WledDeviceProviderTest
{
    #region Constants

    private const string ADDRESS = "127.0.0.1";

    private static readonly TimeSpan POLL_INTERVAL = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan HEARTBEAT_INTERVAL = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan WAIT_TIMEOUT = TimeSpan.FromSeconds(5);

    #endregion

    #region Helper

    private static WledDeviceProviderOptions Options(FakeTimeProvider time, params WledDeviceDefinition[] definitions)
        => new()
           {
               DeviceDefinitions = [.. definitions],
               TimeProvider = time,
               Watch = { PollInterval = POLL_INTERVAL, Debounce = TimeSpan.Zero },
               SessionRetry = { Enabled = false }
           };

    private static WledDeviceProviderOptions Options(FakeTimeProvider time, params string[] addresses)
        => Options(time, [.. addresses.Select(x => new WledDeviceDefinition(x))]);

    private static TestWledNetwork Network(TestWled wled, string address = ADDRESS)
    {
        TestWledNetwork network = new();
        network.Devices[address] = wled;
        return network;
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

    #endregion

    #region Tests

    [TestMethod]
    public void TheOptionsAreValidated()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new WledDeviceProvider(new WledDeviceProviderOptions { DeviceDefinitions = null! }));
        Assert.ThrowsExactly<ArgumentException>(() => new WledDeviceProvider(new WledDeviceProviderOptions { DeviceDefinitions = [null!] }));
        Assert.ThrowsExactly<ArgumentException>(() => new WledDeviceProvider(new WledDeviceProviderOptions { RequestTimeout = TimeSpan.Zero }));

        foreach (string address in new[] { "", " ", "http://wled", "wled/json", "wled?x", "user@wled", "wled:port" })
            Assert.ThrowsExactly<ArgumentException>(() => new WledDeviceProvider(new WledDeviceProviderOptions { DeviceDefinitions = [new WledDeviceDefinition(address)] }), address);

        using WledDeviceProvider provider = new(new WledDeviceProviderOptions { DeviceDefinitions = [new("wled-desk.local"), new("192.168.0.42:8080"), new("[fe80::1]")] });
        Assert.AreEqual("WLED", provider.Name);
        Assert.IsTrue(provider.SupportsControlHandoff);
    }

    [TestMethod]
    public void MacAddressesAreNormalized()
    {
        Assert.AreEqual("a1b2c3d4e5f6", WledDeviceDescriptor.NormalizeMacAddress("a1b2c3d4e5f6"));
        Assert.AreEqual("a1b2c3d4e5f6", WledDeviceDescriptor.NormalizeMacAddress("A1:B2:C3:D4:E5:F6"));
        Assert.AreEqual("a1b2c3d4e5f6", WledDeviceDescriptor.NormalizeMacAddress("a1-b2-c3-d4-e5-f6"));

        Assert.IsNull(WledDeviceDescriptor.NormalizeMacAddress(null));
        Assert.IsNull(WledDeviceDescriptor.NormalizeMacAddress(""));
        Assert.IsNull(WledDeviceDescriptor.NormalizeMacAddress("a1b2c3"));
        Assert.IsNull(WledDeviceDescriptor.NormalizeMacAddress("a1b2c3d4e5gg"));
        Assert.IsNull(WledDeviceDescriptor.NormalizeMacAddress("000000000000"));

        Assert.AreEqual("mac:a1b2c3d4e5f6", WledDeviceDescriptor.GetHardwareKey("wled", "a1b2c3d4e5f6"));
        Assert.AreEqual("address:wled-desk.local", WledDeviceDescriptor.GetHardwareKey("WLED-Desk.local", null));
    }

    [TestMethod]
    public async Task TheDevicesAreLoadedFromTheirInfo()
    {
        using TestWled wled = new() { MacAddress = "A1:B2:C3:D4:E5:F6" };
        using TestWledNetwork network = Network(wled);
        await using WledDeviceProvider provider = new(Options(new FakeTimeProvider(), ADDRESS), null, network);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        IRGBDevice device = result.Devices.Single();
        Assert.AreEqual("WLED:mac:a1b2c3d4e5f6", device.Id.ToString());
        Assert.IsInstanceOfType<ILedStripe>(device);
        Assert.AreEqual(RGBDeviceType.LedStripe, device.DeviceInfo.DeviceType);
        Assert.AreEqual("WLED Desk", device.DeviceInfo.DeviceName);
        Assert.AreEqual(ADDRESS, ((WledRGBDeviceInfo)device.DeviceInfo).Address);
        Assert.AreEqual("a1b2c3d4e5f6", ((WledRGBDeviceInfo)device.DeviceInfo).MacAddress);
        CollectionAssert.AreEqual(new[] { LedId.LedStripe1, LedId.LedStripe2, LedId.LedStripe3 }, device.Leds.Select(x => x.Id).ToArray());
    }

    [TestMethod]
    public async Task TheDefinitionOverridesTheNames()
    {
        using TestWled wled = new();
        using TestWledNetwork network = Network(wled);
        await using WledDeviceProvider provider = new(Options(new FakeTimeProvider(), new WledDeviceDefinition(ADDRESS, "Vendor", "Shelf")), null, network);

        ProviderStartResult result = await provider.StartAsync();

        IRGBDevice device = result.Devices.Single();
        Assert.AreEqual("Vendor", device.DeviceInfo.Manufacturer);
        Assert.AreEqual("Shelf", device.DeviceInfo.Model);
        Assert.AreEqual("Vendor Shelf", device.DeviceInfo.DeviceName);
    }

    [TestMethod]
    public async Task TheOptionsAreCopied()
    {
        using TestWled wled = new();
        using TestWledNetwork network = Network(wled);
        WledDeviceProviderOptions options = Options(new FakeTimeProvider(), ADDRESS);
        await using WledDeviceProvider provider = new(options, null, network);

        options.DeviceDefinitions.Add(new WledDeviceDefinition("127.0.0.2"));
        await provider.StartAsync();

        Assert.AreEqual(1, network.RequestCount);
    }

    [TestMethod]
    public async Task DevicesThatDontAnswerAreSkipped()
    {
        using TestWled wled = new();
        using TestWledNetwork network = Network(wled);
        await using WledDeviceProvider provider = new(Options(new FakeTimeProvider(), "127.0.0.2", ADDRESS, "127.0.0.3"), null, network);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        Assert.AreEqual("WLED:mac:a1b2c3d4e5f6", result.Devices.Single().Id.ToString());
    }

    [TestMethod]
    public async Task ADeviceConfiguredTwiceIsLoadedOnce()
    {
        using TestWled wled = new();
        using TestWledNetwork network = Network(wled);
        network.Devices["127.0.0.1:8080"] = wled;
        await using WledDeviceProvider provider = new(Options(new FakeTimeProvider(), ADDRESS, "127.0.0.1:8080"), null, network);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ADDRESS, ((WledRGBDeviceInfo)result.Devices.Single().DeviceInfo).Address);
    }

    [TestMethod]
    public async Task TheColorsAreSentAsOneDrgbPacket()
    {
        using TestWled wled = new();
        using TestWledNetwork network = Network(wled);
        await using WledDeviceProvider provider = new(Options(new FakeTimeProvider(), ADDRESS), null, network);
        await using RGBSurface surface = new();
        await surface.AddProviderAsync(provider);

        IRGBDevice device = provider.Devices.Single();
        device.Submit([Rgb(1, 0, 0), Rgb(0, 1, 0), Rgb(0, 0, 1)]);
        surface.Update();

        CollectionAssert.AreEqual(new byte[] { 2, 2, 255, 0, 0, 0, 255, 0, 0, 0, 255 }, await wled.ReceiveAsync());
    }

    [TestMethod]
    public async Task LongStripsAreSplitIntoDnrgbPackets()
    {
        using TestWled wled = new() { LedCount = 1000 };
        using TestWledNetwork network = Network(wled);
        await using WledDeviceProvider provider = new(Options(new FakeTimeProvider(), ADDRESS), null, network);
        await using RGBSurface surface = new();
        await surface.AddProviderAsync(provider);

        IRGBDevice device = provider.Devices.Single();
        SetColors(surface, device, Rgb(1, 0, 0));
        await wled.ReceiveAsync();

        // the first LED of every packet tells the frames apart
        SetColors(surface, device, Rgb(0, 0, 1), 600, Rgb(0, 1, 0));

        byte[][] packets = new byte[3][];
        for (int i = 0; i < packets.Length; i++)
            packets[i] = await wled.ReceiveAsync(x => x[4..7] is [0, 0, 255]);

        packets = [.. packets.OrderBy(x => (x[2] << 8) | x[3])];
        CollectionAssert.AreEqual(new byte[] { 4, 2, 0, 0 }, packets[0][..4]);
        CollectionAssert.AreEqual(new byte[] { 4, 2, 489 >> 8, 489 & 0xFF }, packets[1][..4]);
        CollectionAssert.AreEqual(new byte[] { 4, 2, 978 >> 8, 978 & 0xFF }, packets[2][..4]);
        CollectionAssert.AreEqual(new[] { 4 + (489 * 3), 4 + (489 * 3), 4 + (22 * 3) }, packets.Select(x => x.Length).ToArray());

        byte[][] colors = [.. packets.SelectMany(x => x.Skip(4).Chunk(3))];
        Assert.HasCount(1000, colors);
        for (int i = 0; i < colors.Length; i++)
            CollectionAssert.AreEqual(i == 600 ? new byte[] { 0, 255, 0 } : new byte[] { 0, 0, 255 }, colors[i], $"LED {i}");
    }

    [TestMethod]
    public async Task AHeartbeatKeepsWledInRealtimeMode()
    {
        using TestWled wled = new();
        using TestWledNetwork network = Network(wled);
        FakeTimeProvider time = new();
        await using WledDeviceProvider provider = new(Options(time, ADDRESS), null, network);
        await using RGBSurface surface = new();
        await surface.AddProviderAsync(provider);

        SetColors(surface, provider.Devices.Single(), Rgb(0, 1, 0));
        byte[] frame = await wled.ReceiveAsync();

        await WaitUntilAsync(() => wled.HasPacket, time, HEARTBEAT_INTERVAL);

        CollectionAssert.AreEqual(frame, await wled.ReceiveAsync());
    }

    [TestMethod]
    public async Task ADeviceThatStopsAnsweringIsRebound()
    {
        using TestWled wled = new();
        using TestWledNetwork network = Network(wled);
        FakeTimeProvider time = new();
        await using WledDeviceProvider provider = new(Options(time, ADDRESS), null, network);

        IRGBDevice device = (await provider.StartAsync()).Devices.Single();

        wled.IsReachable = false;
        await WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Disconnected, time, POLL_INTERVAL);

        wled.IsReachable = true;
        await WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Connected, time, POLL_INTERVAL);

        Assert.AreSame(device, provider.Devices.Single());
    }

    [TestMethod]
    public async Task ADeviceWithOtherLedsIsReplaced()
    {
        using TestWled wled = new();
        using TestWledNetwork network = Network(wled);
        FakeTimeProvider time = new();
        await using WledDeviceProvider provider = new(Options(time, ADDRESS), null, network);

        IRGBDevice device = (await provider.StartAsync()).Devices.Single();

        wled.LedCount = 5;
        await WaitUntilAsync(() => provider.Devices.Single().Leds.Count == 5, time, POLL_INTERVAL);

        Assert.AreNotSame(device, provider.Devices.Single());
        Assert.AreEqual(device.Id, provider.Devices.Single().Id);
    }

    [TestMethod]
    public async Task ADeviceIsSentToItsNewPort()
    {
        using TestWled wled = new();
        using TestWled moved = new();
        using TestWledNetwork network = Network(wled);
        FakeTimeProvider time = new();
        await using WledDeviceProvider provider = new(Options(time, ADDRESS), null, network);
        await using RGBSurface surface = new();
        await surface.AddProviderAsync(provider);

        IRGBDevice device = provider.Devices.Single();
        SetColors(surface, device, Rgb(1, 0, 0));
        await wled.ReceiveAsync();

        // the same device answers with another port, the poll after the next one starts once the next one picked it up
        int requests = network.RequestCount;
        network.Devices[ADDRESS] = moved;
        await WaitUntilAsync(() => network.RequestCount > (requests + 1), time, POLL_INTERVAL);

        // heartbeats of the old colors can arrive first
        SetColors(surface, device, Rgb(0, 0, 1));

        CollectionAssert.AreEqual(new byte[] { 2, 2, 0, 0, 255, 0, 0, 255, 0, 0, 255 }, await moved.ReceiveAsync(x => x[4] == 255));
        Assert.AreSame(device, provider.Devices.Single());
    }

    [TestMethod]
    public async Task TheControlCanBeHandedOver()
    {
        using TestWled wled = new();
        using TestWledNetwork network = Network(wled);
        await using WledDeviceProvider provider = new(Options(new FakeTimeProvider(), ADDRESS), null, network);

        IRGBDevice device = (await provider.StartAsync()).Devices.Single();

        await provider.ReleaseControlAsync();
        Assert.AreEqual(DeviceConnectionState.Suspended, device.ConnectionState);

        await provider.ResumeControlAsync();
        Assert.AreEqual(DeviceConnectionState.Connected, device.ConnectionState);
    }

    #endregion
}
