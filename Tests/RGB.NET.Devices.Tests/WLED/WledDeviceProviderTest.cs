using System;
using System.Buffers.Binary;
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

    // A device that is switched off does not answer, Windows refuses the closed port only after seconds
    private static readonly TimeSpan REQUEST_TIMEOUT = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan POLL_INTERVAL = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan HEARTBEAT_INTERVAL = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan WAIT_TIMEOUT = TimeSpan.FromSeconds(5);

    #endregion

    #region Helper

    private static WledDeviceProviderOptions Options(FakeTimeProvider time, params WledDeviceDefinition[] definitions)
        => new()
           {
               DeviceDefinitions = [.. definitions],
               RequestTimeout = REQUEST_TIMEOUT,
               TimeProvider = time,
               Watch = { PollInterval = POLL_INTERVAL, Debounce = TimeSpan.Zero },
               SessionRetry = { Enabled = false }
           };

    private static WledDeviceProviderOptions Options(FakeTimeProvider time, params TestWled[] devices)
        => Options(time, [.. devices.Select(x => new WledDeviceDefinition(x.Address))]);

    private static async Task<TestWled> SwitchedOffAsync()
    {
        TestWled wled = new();
        await wled.UnplugAsync();
        return wled;
    }

    // The fake time is moved on while waiting to let polls and heartbeats happen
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

        // Invalid definitions are skipped instead of failing the provider
        foreach (string address in new[] { "", " ", "http://wled", "wled/json", "wled?x", "user@wled", "wled:port" })
        {
            WledDeviceDefinition definition = new(address);
            WledDeviceProviderOptions options = new() { DeviceDefinitions = [new("wled-desk.local"), definition] };

            OptionsProblem problem = options.GetProblems().Single();
            Assert.AreSame(definition, problem.Definition, address);
            Assert.AreEqual(nameof(WledDeviceDefinition.Address), problem.Property);

            using WledDeviceProvider skipping = new(options);
        }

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
    public void VersionsWithoutDdpAreRecognized()
    {
        Assert.IsTrue(WledAPI.SupportsDdp("0.11.0"));
        Assert.IsTrue(WledAPI.SupportsDdp("0.11"));
        Assert.IsTrue(WledAPI.SupportsDdp("0.15.0-b6"));
        Assert.IsTrue(WledAPI.SupportsDdp("0.14.1-b30.37"));
        Assert.IsTrue(WledAPI.SupportsDdp("1.0.0"));

        Assert.IsFalse(WledAPI.SupportsDdp("0.10.2"));
        Assert.IsFalse(WledAPI.SupportsDdp("0.10.2-b1"));
        Assert.IsFalse(WledAPI.SupportsDdp("0.9.1"));

        // Versions that cannot be read are tried
        Assert.IsTrue(WledAPI.SupportsDdp(null));
        Assert.IsTrue(WledAPI.SupportsDdp(""));
        Assert.IsTrue(WledAPI.SupportsDdp("dev"));
        Assert.IsTrue(WledAPI.SupportsDdp("1"));
    }

    [TestMethod]
    public async Task TheDevicesAreLoadedFromTheirInfo()
    {
        await using TestWled wled = new() { MacAddress = "A1:B2:C3:D4:E5:F6" };
        await using WledDeviceProvider provider = new(Options(new FakeTimeProvider(), wled));

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        IRGBDevice device = result.Devices.Single();
        Assert.AreEqual("WLED:mac:a1b2c3d4e5f6", device.Id.ToString());
        Assert.AreEqual(RGBDeviceType.LedStripe, device.DeviceInfo.DeviceType);
        Assert.AreEqual("WLED Desk", device.DeviceInfo.DeviceName);
        Assert.AreEqual(wled.Address, ((WledRGBDeviceInfo)device.DeviceInfo).Address);
        Assert.AreEqual("a1b2c3d4e5f6", ((WledRGBDeviceInfo)device.DeviceInfo).MacAddress);
        CollectionAssert.AreEqual(new[] { LedId.LedStripe1, LedId.LedStripe2, LedId.LedStripe3 }, device.Leds.Select(x => x.Id).ToArray());
    }

    [TestMethod]
    public async Task AMatrixIsLaidOutRowByRow()
    {
        // A 3x2 matrix and one LED after it
        await using TestWled wled = new() { LedCount = 7, MatrixWidth = 3, MatrixHeight = 2 };
        await using WledDeviceProvider provider = new(Options(new FakeTimeProvider(), wled));

        ProviderStartResult result = await provider.StartAsync();

        IRGBDevice device = result.Devices.Single();
        Assert.AreEqual(RGBDeviceType.LedMatrix, device.DeviceInfo.DeviceType);
        Assert.AreEqual(3, ((WledRGBDeviceInfo)device.DeviceInfo).MatrixWidth);
        Assert.AreEqual(2, ((WledRGBDeviceInfo)device.DeviceInfo).MatrixHeight);
        CollectionAssert.AreEqual(new[] { new Point(0, 0), new Point(10, 0), new Point(20, 0), new Point(0, 10), new Point(10, 10), new Point(20, 10), new Point(0, 20) },
                                  device.Leds.Select(x => x.Location).ToArray());
        Assert.AreEqual(LedId.LedStripe4, device.Leds.Single(x => x.Location == new Point(0, 10)).Id);
    }

    [TestMethod]
    public async Task AMatrixLargerThanTheLedsIsIgnored()
    {
        await using TestWled wled = new() { MatrixWidth = 2, MatrixHeight = 2 };
        await using WledDeviceProvider provider = new(Options(new FakeTimeProvider(), wled));

        ProviderStartResult result = await provider.StartAsync();

        IRGBDevice device = result.Devices.Single();
        Assert.AreEqual(RGBDeviceType.LedStripe, device.DeviceInfo.DeviceType);
        Assert.AreEqual(0, ((WledRGBDeviceInfo)device.DeviceInfo).MatrixWidth);
        CollectionAssert.AreEqual(new[] { new Point(0, 0), new Point(10, 0), new Point(20, 0) }, device.Leds.Select(x => x.Location).ToArray());
    }

    [TestMethod]
    public async Task AChangedMatrixGetsANewDevice()
    {
        await using TestWled wled = new() { LedCount = 4, MatrixWidth = 2, MatrixHeight = 2 };
        FakeTimeProvider time = new();
        await using WledDeviceProvider provider = new(Options(time, wled));

        IRGBDevice device = (await provider.StartAsync()).Devices.Single();

        // The same LEDs in a row
        await wled.UnplugAsync();
        await WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Disconnected, time, POLL_INTERVAL);
        wled.MatrixWidth = 4;
        wled.MatrixHeight = 1;
        wled.Plug();
        await WaitUntilAsync(() => provider.Devices.Any(x => x != device), time, POLL_INTERVAL);

        IRGBDevice replaced = provider.Devices.Single();
        Assert.AreEqual(new Point(30, 0), replaced.Leds.Last().Location);
    }

    [TestMethod]
    public async Task TheDefinitionOverridesTheNames()
    {
        await using TestWled wled = new();
        await using WledDeviceProvider provider = new(Options(new FakeTimeProvider(), new WledDeviceDefinition(wled.Address, "Vendor", "Shelf")));

        ProviderStartResult result = await provider.StartAsync();

        IRGBDevice device = result.Devices.Single();
        Assert.AreEqual("Vendor", device.DeviceInfo.Manufacturer);
        Assert.AreEqual("Shelf", device.DeviceInfo.Model);
        Assert.AreEqual("Vendor Shelf", device.DeviceInfo.DeviceName);
    }

    [TestMethod]
    public async Task TheOptionsAreCopied()
    {
        await using TestWled wled = new();
        await using TestWled added = new();
        WledDeviceProviderOptions options = Options(new FakeTimeProvider(), wled);
        await using WledDeviceProvider provider = new(options);

        options.DeviceDefinitions.Add(new WledDeviceDefinition(added.Address));
        await provider.StartAsync();

        Assert.AreEqual(1, wled.RequestCount);
        Assert.AreEqual(0, added.RequestCount);
    }

    [TestMethod]
    public async Task DevicesThatDontAnswerAreSkipped()
    {
        await using TestWled before = await SwitchedOffAsync();
        await using TestWled wled = new();
        await using TestWled after = await SwitchedOffAsync();
        await using WledDeviceProvider provider = new(Options(new FakeTimeProvider(), before, wled, after));

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        Assert.AreEqual("WLED:mac:a1b2c3d4e5f6", result.Devices.Single().Id.ToString());
    }

    [TestMethod]
    public async Task ADeviceConfiguredTwiceIsLoadedOnce()
    {
        await using TestWled wled = new();
        // The same device at another address, like its host name next to its IP, tells the same MAC address
        await using TestWled again = new();
        await using WledDeviceProvider provider = new(Options(new FakeTimeProvider(), wled, again));

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(wled.Address, ((WledRGBDeviceInfo)result.Devices.Single().DeviceInfo).Address);
    }

    [TestMethod]
    public async Task DevicesWithoutDdpAreSkippedUntilTheyAreUpdated()
    {
        await using TestWled wled = new() { Version = "0.10.2" };
        FakeTimeProvider time = new();
        TestLogger logger = new();
        await using WledDeviceProvider provider = new(Options(time, wled), logger);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        Assert.IsEmpty(result.Devices);

        // The poll before the last one is done, it is logged once and not as unreachable
        int requests = wled.RequestCount;
        await WaitUntilAsync(() => wled.RequestCount > (requests + 1), time, POLL_INTERVAL);
        Assert.AreEqual(1, logger.Count(8003));
        Assert.AreEqual(0, logger.Count(8000));

        wled.Version = "0.11.0";
        await WaitUntilAsync(() => provider.Devices.Any(), time, POLL_INTERVAL);
    }

    [TestMethod]
    public async Task AnInfoLargerThanWledSendsIsNotRead()
    {
        await using TestWled wled = new() { Padding = 1024 * 1024 };
        TestLogger logger = new();
        await using WledDeviceProvider provider = new(Options(new FakeTimeProvider(), wled), logger);

        ProviderStartResult result = await provider.StartAsync();

        Assert.IsEmpty(result.Devices);
        Assert.AreEqual(1, logger.Count(8000));
    }

    [TestMethod]
    public async Task TheColorsAreSentAsOneDdpPacket()
    {
        await using TestWled wled = new();
        await using WledDeviceProvider provider = new(Options(new FakeTimeProvider(), wled));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);

        IRGBDevice device = provider.Devices.Single();
        device.Submit([Rgb(1, 0, 0), Rgb(0, 1, 0), Rgb(0, 0, 1)]);
        surface.Update();

        // Version 1 with push, sequence, RGB 8 bit, display, offset, length and the colors
        CollectionAssert.AreEqual(new byte[] { 0x41, 1, 0x0B, 1, 0, 0, 0, 0, 0, 9, 255, 0, 0, 0, 255, 0, 0, 0, 255 }, await wled.ReceiveAsync());
    }

    [TestMethod]
    public async Task LongStripsAreSplitIntoSeveralDdpPackets()
    {
        await using TestWled wled = new() { LedCount = 1000 };
        await using WledDeviceProvider provider = new(Options(new FakeTimeProvider(), wled));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);

        IRGBDevice device = provider.Devices.Single();
        SetColors(surface, device, Rgb(1, 0, 0));
        await wled.ReceiveAsync();

        // The first LED of every packet tells the frames apart
        SetColors(surface, device, Rgb(0, 0, 1), 600, Rgb(0, 1, 0));

        byte[][] packets = new byte[3][];
        for (int i = 0; i < packets.Length; i++)
            packets[i] = await wled.ReceiveAsync(x => x[10..13] is [0, 0, 255]);

        packets = [.. packets.OrderBy(x => BinaryPrimitives.ReadUInt32BigEndian(x.AsSpan(4)))];
        CollectionAssert.AreEqual(new uint[] { 0, 480 * 3, 960 * 3 }, packets.Select(x => BinaryPrimitives.ReadUInt32BigEndian(x.AsSpan(4))).ToArray());
        CollectionAssert.AreEqual(new ushort[] { 480 * 3, 480 * 3, 40 * 3 }, packets.Select(x => BinaryPrimitives.ReadUInt16BigEndian(x.AsSpan(8))).ToArray());
        CollectionAssert.AreEqual(new[] { 10 + (480 * 3), 10 + (480 * 3), 10 + (40 * 3) }, packets.Select(x => x.Length).ToArray());
        Assert.IsTrue(packets.All(x => x[2..4] is [0x0B, 1]));

        // Only the last one shows the frame
        CollectionAssert.AreEqual(new byte[] { 0x40, 0x40, 0x41 }, packets.Select(x => x[0]).ToArray());

        // The sequence counts on with every packet
        Assert.AreEqual((packets[0][1] % 15) + 1, packets[1][1]);
        Assert.AreEqual((packets[1][1] % 15) + 1, packets[2][1]);

        byte[][] colors = [.. packets.SelectMany(x => x.Skip(10).Chunk(3))];
        Assert.HasCount(1000, colors);
        for (int i = 0; i < colors.Length; i++)
            CollectionAssert.AreEqual(i == 600 ? new byte[] { 0, 255, 0 } : new byte[] { 0, 0, 255 }, colors[i], $"LED {i}");
    }

    [TestMethod]
    public async Task AHeartbeatKeepsWledInRealtimeMode()
    {
        await using TestWled wled = new();
        FakeTimeProvider time = new();
        await using WledDeviceProvider provider = new(Options(time, wled));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);

        SetColors(surface, provider.Devices.Single(), Rgb(0, 1, 0));
        byte[] frame = await wled.ReceiveAsync();

        await WaitUntilAsync(() => wled.HasPacket, time, HEARTBEAT_INTERVAL);
        byte[] heartbeat = await wled.ReceiveAsync();

        // The same frame with the next sequence number
        Assert.AreEqual((frame[1] % 15) + 1, heartbeat[1]);
        Assert.AreEqual(frame[0], heartbeat[0]);
        CollectionAssert.AreEqual(frame[2..], heartbeat[2..]);
    }

    [TestMethod]
    public async Task TheControlCanBeHandedOver()
    {
        await using TestWled wled = new();
        await using WledDeviceProvider provider = new(Options(new FakeTimeProvider(), wled));

        IRGBDevice device = (await provider.StartAsync()).Devices.Single();

        await provider.ReleaseControlAsync();
        Assert.AreEqual(DeviceConnectionState.Suspended, device.ConnectionState);

        await provider.ResumeControlAsync();
        Assert.AreEqual(DeviceConnectionState.Connected, device.ConnectionState);
    }

    #endregion
}
