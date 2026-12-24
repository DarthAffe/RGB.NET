using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.LIFX;

namespace RGB.NET.Devices.Tests.LIFX;

[TestClass]
public class LifxDeviceProviderTest
{
    #region Constants

    private static readonly TimeSpan REQUEST_TIMEOUT = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan POLL_INTERVAL = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan HEARTBEAT_INTERVAL = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan WAIT_TIMEOUT = TimeSpan.FromSeconds(5);

    private const int HEADER_SIZE = 36;

    private static readonly (ushort, ushort, ushort, ushort) RED = (0, 65535, 65535, 6500);
    private static readonly (ushort, ushort, ushort, ushort) GREEN = (21845, 65535, 65535, 6500);
    private static readonly (ushort, ushort, ushort, ushort) BLUE = (43691, 65535, 65535, 6500);

    #endregion

    #region Helper

    private static LifxDeviceProviderOptions Options(FakeTimeProvider time, params LifxDeviceDefinition[] definitions)
        => new()
           {
               DeviceDefinitions = [.. definitions],
               RequestTimeout = REQUEST_TIMEOUT,
               TimeProvider = time,
               Watch = { PollInterval = POLL_INTERVAL, Debounce = TimeSpan.Zero },
               SessionRetry = { Enabled = false },
               // The fake time does not move on by itself, the interval of the provider is tested on its own
               MinUpdateInterval = TimeSpan.Zero
           };

    private static LifxDeviceProviderOptions Options(FakeTimeProvider time, params TestLifx[] devices)
        => Options(time, [.. devices.Select(x => new LifxDeviceDefinition(x.Address))]);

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

    private static async Task<(LifxDeviceProvider Provider, RGBSurface Surface, IRGBDevice Device)> StartAsync(TestLifx lifx, FakeTimeProvider time = null)
    {
        LifxDeviceProvider provider = new(Options(time ?? new FakeTimeProvider(), lifx));
        RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider, options => options.OwnsProvider = true);

        // The first frame opens the flow to the device, the tests look at a later one
        IRGBDevice device = provider.Devices.Single();
        SetColors(surface, device, Rgb(1, 0, 0));
        lifx.Receive(x => true);

        return (provider, surface, device);
    }

    private static (ushort, ushort, ushort, ushort) FirstColor(byte[] packet, int colorsOffset) => TestLifx.ReadColor(packet, HEADER_SIZE + colorsOffset);

    #endregion

    #region Tests

    [TestMethod]
    public void TheOptionsAreValidated()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new LifxDeviceProvider(new LifxDeviceProviderOptions { DeviceDefinitions = null! }));
        Assert.ThrowsExactly<ArgumentException>(() => new LifxDeviceProvider(new LifxDeviceProviderOptions { DeviceDefinitions = [null!] }));
        Assert.ThrowsExactly<ArgumentException>(() => new LifxDeviceProvider(new LifxDeviceProviderOptions { Discovery = null! }));
        Assert.ThrowsExactly<ArgumentException>(() => new LifxDeviceProvider(new LifxDeviceProviderOptions { RequestTimeout = TimeSpan.Zero }));
        Assert.ThrowsExactly<ArgumentException>(() => new LifxDeviceProvider(new LifxDeviceProviderOptions { RequestTimeout = System.Threading.Timeout.InfiniteTimeSpan }));
        Assert.ThrowsExactly<ArgumentException>(() => new LifxDeviceProvider(new LifxDeviceProviderOptions { Discovery = { Address = "lifx.local" } }));
        Assert.ThrowsExactly<ArgumentException>(() => new LifxDeviceProvider(new LifxDeviceProviderOptions { Discovery = { Address = "ff02::1" } }));
        Assert.ThrowsExactly<ArgumentException>(() => new LifxDeviceProvider(new LifxDeviceProviderOptions { Discovery = { Port = 0 } }));

        // Invalid definitions are skipped instead of failing the provider
        foreach (string address in new[] { "", " ", "udp://lifx", "lifx/x", "lifx?x", "user@lifx", "lifx:port", "lifx:0", "[fe80::1]", "[fe80::1]:56700" })
        {
            LifxDeviceDefinition definition = new(address);
            LifxDeviceProviderOptions options = new() { DeviceDefinitions = [new("lifx-desk.local"), definition] };

            OptionsProblem problem = options.GetProblems().Single();
            Assert.AreSame(definition, problem.Definition, address);
            Assert.AreEqual(nameof(LifxDeviceDefinition.Address), problem.Property);

            using LifxDeviceProvider skipping = new(options);
        }

        using LifxDeviceProvider provider = new(new LifxDeviceProviderOptions { DeviceDefinitions = [new("lifx-desk.local"), new("192.168.0.42:56701")] });
        Assert.AreEqual("LIFX", provider.Name);
        Assert.IsTrue(provider.SupportsControlHandoff);
    }

    [TestMethod]
    public void AddressesDefaultToThePortOfTheProtocol()
    {
        Assert.IsTrue(new LifxDeviceDefinition("lifx-desk.local").TryParseAddress(out string host, out int port));
        Assert.AreEqual(("lifx-desk.local", 56700), (host, port));

        Assert.IsTrue(new LifxDeviceDefinition("192.168.0.42:56701").TryParseAddress(out host, out port));
        Assert.AreEqual(("192.168.0.42", 56701), (host, port));
    }

    [TestMethod]
    public void ThePacketsHaveTheLayoutOfTheDocs()
    {
        // The SetColor of "Encoding a LIFX packet": full brightness green to d073d5001337 with source 2, sequence 1 and an acknowledgement
        LifxSerial serial = LifxSerial.Read([0xD0, 0x73, 0xD5, 0x00, 0x13, 0x37]);
        byte[] packet = LifxPacket.Create(LifxMessageType.SetColor, LifxMessages.SET_COLOR_SIZE, 2, serial, LifxPacket.ACK_REQUIRED);
        packet[LifxPacket.SEQUENCE_OFFSET] = 1;
        LifxColor.Write(packet.AsSpan(HEADER_SIZE + LifxMessages.SET_COLOR_COLOR_OFFSET), Rgb(0, 1, 0), 3500);

        Assert.AreEqual("3100001402000000d073d500133700000000000000000201000000000000000066000000005555ffffffffac0d00000000", Convert.ToHexStringLower(packet));
        Assert.AreEqual("d073d5001337", serial.ToString());

        Assert.IsTrue(LifxPacket.TryReadHeader(packet, out LifxHeader header));
        Assert.AreEqual(new LifxHeader(49, 2, serial, 1, LifxMessageType.SetColor), header);

        // A message for all devices is tagged
        byte[] broadcast = LifxPacket.Create(LifxMessageType.GetService, 0, 2, default);
        Assert.AreEqual("2400003402000000", Convert.ToHexStringLower(broadcast.AsSpan(0, 8)));
    }

    [TestMethod]
    public void ColorsAreConvertedToHsbk()
    {
        static (ushort, ushort, ushort, ushort) Convert(Color color)
        {
            byte[] data = new byte[8];
            LifxColor.Write(data, color);
            return TestLifx.ReadColor(data, 0);
        }

        Assert.AreEqual(RED, Convert(Rgb(1, 0, 0)));
        Assert.AreEqual(GREEN, Convert(Rgb(0, 1, 0)));
        Assert.AreEqual(BLUE, Convert(Rgb(0, 0, 1)));
        Assert.AreEqual(((ushort)0, (ushort)0, (ushort)65535, (ushort)6500), Convert(Rgb(1, 1, 1)));
        Assert.AreEqual(((ushort)0, (ushort)0, (ushort)0, (ushort)6500), Convert(Rgb(0, 0, 0)));
        Assert.AreEqual(((ushort)0, (ushort)0, (ushort)32896, (ushort)6500), Convert(Color.FromRgb(128, 128, 128)));

        // The hue wraps around at 360 degrees
        Assert.AreEqual(0, LifxColor.GetHue(360));
        Assert.AreEqual(65535, LifxColor.GetHue(359.997f));
        Assert.AreEqual(0, LifxColor.GetHue(float.NaN));
        Assert.AreEqual(0, LifxColor.GetValue(float.NaN));
        Assert.AreEqual(65535, LifxColor.GetValue(2));
    }

    [TestMethod]
    public void TilesAreTurnedLikeTheyHang()
    {
        Assert.AreEqual(LifxTileOrientation.RightSideUp, LifxTile.GetOrientation(0, -100, 0));
        Assert.AreEqual(LifxTileOrientation.UpsideDown, LifxTile.GetOrientation(0, 100, 0));
        Assert.AreEqual(LifxTileOrientation.RotatedRight, LifxTile.GetOrientation(100, 0, 0));
        Assert.AreEqual(LifxTileOrientation.RotatedLeft, LifxTile.GetOrientation(-100, 0, 0));
        Assert.AreEqual(LifxTileOrientation.RightSideUp, LifxTile.GetOrientation(0, 0, 100));
        Assert.AreEqual(LifxTileOrientation.RightSideUp, LifxTile.GetOrientation(-1, -1, -1));

        // The zone that gets the top left pixel of an upright image in the LAN protocol is the one placed there
        LifxTile right = new(8, 8, 0, 0, LifxTileOrientation.RotatedRight, 1);
        LifxTile left = new(8, 8, 0, 0, LifxTileOrientation.RotatedLeft, 1);
        LifxTile upsideDown = new(8, 8, 0, 0, LifxTileOrientation.UpsideDown, 1);
        Assert.AreEqual((0, 0), right.GetPosition(7 * 8));
        Assert.AreEqual((0, 0), left.GetPosition(7));
        Assert.AreEqual((0, 0), upsideDown.GetPosition(63));

        // Only square tiles turn
        Assert.AreEqual((0, 1), new LifxTile(16, 8, 0, 0, LifxTileOrientation.RotatedRight, 2).GetPosition(16));
    }

    [TestMethod]
    public async Task TheDevicesAreLoadedFromTheirAnswers()
    {
        using TestLifx lifx = new();
        await using LifxDeviceProvider provider = new(Options(new FakeTimeProvider(), lifx));

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        IRGBDevice device = result.Devices.Single();
        Assert.AreEqual("LIFX:serial:d073d5001337", device.Id.ToString());
        Assert.AreEqual(RGBDeviceType.Unknown, device.DeviceInfo.DeviceType);
        Assert.AreEqual("LIFX Desk", device.DeviceInfo.DeviceName);
        CollectionAssert.AreEqual(new[] { LedId.Custom1 }, device.Leds.Select(x => x.Id).ToArray());

        LifxRGBDeviceInfo info = (LifxRGBDeviceInfo)device.DeviceInfo;
        Assert.AreEqual(lifx.Address, info.Address);
        Assert.AreEqual("d073d5001337", info.SerialNumber);
        Assert.AreEqual(32, info.ProductId);
        Assert.AreEqual(LifxZoneLayout.SingleZone, info.ZoneLayout);
    }

    [TestMethod]
    public async Task TheZonesAreAskedFor()
    {
        static async Task<IRGBDevice> LoadAsync(TestLifx lifx)
        {
            await using LifxDeviceProvider provider = new(Options(new FakeTimeProvider(), lifx));
            return (await provider.StartAsync()).Devices.Single();
        }

        using (TestLifx legacy = new() { Kind = TestLifxKind.LegacyStrip, ZoneCount = 5 })
        {
            IRGBDevice device = await LoadAsync(legacy);
            Assert.AreEqual(LifxZoneLayout.Linear, ((LifxRGBDeviceInfo)device.DeviceInfo).ZoneLayout);
            Assert.AreEqual(RGBDeviceType.LedStripe, device.DeviceInfo.DeviceType);
            CollectionAssert.AreEqual(Enumerable.Range(0, 5).Select(x => LedId.LedStripe1 + x).ToArray(), device.Leds.Select(x => x.Id).ToArray());
        }

        using (TestLifx extended = new() { Kind = TestLifxKind.ExtendedStrip, ZoneCount = 100 })
        {
            IRGBDevice device = await LoadAsync(extended);
            Assert.AreEqual(LifxZoneLayout.ExtendedLinear, ((LifxRGBDeviceInfo)device.DeviceInfo).ZoneLayout);
            Assert.AreEqual(100, device.Leds.Count);
        }

        using (TestLifx matrix = new() { Kind = TestLifxKind.Matrix, Tiles = [new TestTile(8, 8), new TestTile(8, 8, 1)] })
        {
            IRGBDevice device = await LoadAsync(matrix);
            Assert.AreEqual(LifxZoneLayout.Matrix, ((LifxRGBDeviceInfo)device.DeviceInfo).ZoneLayout);
            Assert.AreEqual(RGBDeviceType.LedMatrix, device.DeviceInfo.DeviceType);
            CollectionAssert.AreEqual(Enumerable.Range(0, 128).Select(x => LedId.LedMatrix1 + x).ToArray(), device.Leds.Select(x => x.Id).ToArray());
        }

        // Requests that are not supported can be answered with StateUnhandled
        using (TestLifx bulb = new() { AnswersUnhandled = true })
            Assert.AreEqual(LifxZoneLayout.SingleZone, ((LifxRGBDeviceInfo)(await LoadAsync(bulb)).DeviceInfo).ZoneLayout);
    }

    [TestMethod]
    public async Task TilesArePlacedAsSetInTheApp()
    {
        using TestLifx lifx = new() { Kind = TestLifxKind.Matrix, Tiles = [new TestTile(8, 8), new TestTile(8, 8, 1, -0.5f), new TestTile(8, 8, -1, 0, AccelX: 100)] };
        await using LifxDeviceProvider provider = new(Options(new FakeTimeProvider(), lifx));

        IRGBDevice device = (await provider.StartAsync()).Devices.Single();

        // The second tile is right of the first and half a tile lower, the rotated third one is left of it
        Assert.AreEqual(new Point(80, 0), device.Leds[LedId.LedMatrix1]!.Location);
        Assert.AreEqual(new Point(150, 70), device.Leds[LedId.LedMatrix1 + 63]!.Location);
        Assert.AreEqual(new Point(160, 40), device.Leds[LedId.LedMatrix1 + 64]!.Location);

        // Turned right, its first zone is at the top right and the zones of a row go down
        Assert.AreEqual(new Point(70, 0), device.Leds[LedId.LedMatrix1 + 128]!.Location);
        Assert.AreEqual(new Point(70, 10), device.Leds[LedId.LedMatrix1 + 129]!.Location);
    }

    [TestMethod]
    public async Task TilesWiderThanASet64AreNotLoadedAsMatrix()
    {
        using TestLifx lifx = new() { Kind = TestLifxKind.Matrix, Tiles = [new TestTile(100, 2)] };
        await using LifxDeviceProvider provider = new(Options(new FakeTimeProvider(), lifx));

        IRGBDevice device = (await provider.StartAsync()).Devices.Single();

        Assert.AreEqual(LifxZoneLayout.SingleZone, ((LifxRGBDeviceInfo)device.DeviceInfo).ZoneLayout);
    }

    [TestMethod]
    public async Task ADeviceThatOnlyAnswersItsLabelIsLoadedWithItsZonesLater()
    {
        using TestLifx lifx = new() { Kind = TestLifxKind.ExtendedStrip, ZoneCount = 10, AnswersOnlyTheLabel = true };
        FakeTimeProvider time = new();
        TestLogger logger = new();
        await using LifxDeviceProvider provider = new(Options(time, lifx), logger);

        // Without an answer to the zones it is not known what it is
        ProviderStartResult result = await provider.StartAsync();
        Assert.IsEmpty(result.Devices);
        Assert.AreEqual(1, logger.Count(17000));

        lifx.AnswersOnlyTheLabel = false;
        await WaitUntilAsync(() => provider.Devices.Any(), time, POLL_INTERVAL);

        Assert.AreEqual(LifxZoneLayout.ExtendedLinear, ((LifxRGBDeviceInfo)provider.Devices.Single().DeviceInfo).ZoneLayout);
        Assert.AreEqual(10, provider.Devices.Single().Leds.Count);
    }

    [TestMethod]
    public async Task TheDefinitionOverridesTheNames()
    {
        using TestLifx lifx = new();
        await using LifxDeviceProvider provider = new(Options(new FakeTimeProvider(), new LifxDeviceDefinition(lifx.Address, "Vendor", "Shelf")));

        IRGBDevice device = (await provider.StartAsync()).Devices.Single();

        Assert.AreEqual("Vendor", device.DeviceInfo.Manufacturer);
        Assert.AreEqual("Shelf", device.DeviceInfo.Model);
        Assert.AreEqual("Vendor Shelf", device.DeviceInfo.DeviceName);
    }

    [TestMethod]
    public async Task TheOptionsAreCopied()
    {
        using TestLifx lifx = new();
        using TestLifx added = new();
        LifxDeviceProviderOptions options = Options(new FakeTimeProvider(), lifx);
        await using LifxDeviceProvider provider = new(options);

        options.DeviceDefinitions.Add(new LifxDeviceDefinition(added.Address));
        await provider.StartAsync();

        Assert.IsGreaterThan(0, lifx.RequestCount);
        Assert.AreEqual(0, added.RequestCount);
    }

    [TestMethod]
    public async Task DevicesThatDoNotAnswerAreSkipped()
    {
        using TestLifx before = new();
        using TestLifx lifx = new();
        using TestLifx after = new();
        before.Unplug();
        after.Unplug();
        TestLogger logger = new();
        await using LifxDeviceProvider provider = new(Options(new FakeTimeProvider(), before, lifx, after), logger);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        Assert.AreEqual("LIFX:serial:d073d5001337", result.Devices.Single().Id.ToString());
        Assert.AreEqual(2, logger.Count(17000));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task SwitchesAreNotLoaded(bool isDiscovered)
    {
        using TestLifx lifx = new() { ProductId = 70, AnswersUnhandled = true };
        FakeTimeProvider time = new();
        TestLogger logger = new();
        LifxDeviceProviderOptions options = isDiscovered ? Options(time, definitions: []) : Options(time, lifx);
        options.Discovery = new LifxDiscoveryOptions { Enabled = isDiscovered, Address = "127.0.0.1", Port = lifx.Port };
        await using LifxDeviceProvider provider = new(options, logger);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        Assert.IsEmpty(result.Devices);

        // It is only reported once
        int requestCount = lifx.RequestCount;
        await WaitUntilAsync(() => lifx.RequestCount > (requestCount + 4), time, POLL_INTERVAL);
        Assert.IsEmpty(provider.Devices);
        Assert.AreEqual(1, logger.Count(17000));
    }

    [TestMethod]
    public async Task ADeviceConfiguredTwiceIsLoadedOnce()
    {
        using TestLifx lifx = new();
        TestLogger logger = new();
        await using LifxDeviceProvider provider = new(Options(new FakeTimeProvider(), new LifxDeviceDefinition(lifx.Address), new LifxDeviceDefinition($"localhost:{lifx.Port}")), logger);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(lifx.Address, ((LifxRGBDeviceInfo)result.Devices.Single().DeviceInfo).Address);
        Assert.AreEqual(1, logger.Count(17001));
    }

    [TestMethod]
    public async Task DevicesAreFoundBySearching()
    {
        using TestLifx lifx = new();
        LifxDeviceProviderOptions options = Options(new FakeTimeProvider(), definitions: []);
        options.Discovery = new LifxDiscoveryOptions { Enabled = true, Address = "127.0.0.1", Port = lifx.Port };
        await using LifxDeviceProvider provider = new(options);

        IRGBDevice device = (await provider.StartAsync()).Devices.Single();

        Assert.AreEqual("LIFX:serial:d073d5001337", device.Id.ToString());
        Assert.AreEqual(lifx.Address, ((LifxRGBDeviceInfo)device.DeviceInfo).Address);
    }

    [TestMethod]
    public async Task AConfiguredDeviceThatIsFoundKeepsItsConfiguration()
    {
        using TestLifx lifx = new();
        TestLogger logger = new();
        LifxDeviceProviderOptions options = Options(new FakeTimeProvider(), new LifxDeviceDefinition(lifx.Address, model: "Shelf"));
        options.Discovery = new LifxDiscoveryOptions { Enabled = true, Address = "127.0.0.1", Port = lifx.Port };
        await using LifxDeviceProvider provider = new(options, logger);

        IRGBDevice device = (await provider.StartAsync()).Devices.Single();

        Assert.AreEqual("Shelf", device.DeviceInfo.Model);
        Assert.AreEqual(0, logger.Count(17001));
    }

    [TestMethod]
    public async Task BulbsGetOneSetColor()
    {
        using TestLifx lifx = new();
        (LifxDeviceProvider _, RGBSurface surface, IRGBDevice device) = await StartAsync(lifx);
        await using RGBSurface _ = surface;

        SetColors(surface, device, Rgb(0, 0, 1));

        byte[] packet = lifx.Receive(x => (TestLifx.GetType(x) == 102) && (FirstColor(x, 1) == BLUE));
        Assert.HasCount(HEADER_SIZE + 13, packet);
        CollectionAssert.AreEqual(lifx.Serial, packet[8..14]);

        // No transition and no answer asked for
        Assert.AreEqual(0u, BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(HEADER_SIZE + 9)));
        Assert.AreEqual(0, packet[22]);
    }

    [TestMethod]
    public async Task ExtendedStripsAreSentIn82Zones()
    {
        using TestLifx lifx = new() { Kind = TestLifxKind.ExtendedStrip, ZoneCount = 100 };
        (LifxDeviceProvider _, RGBSurface surface, IRGBDevice device) = await StartAsync(lifx);
        await using RGBSurface _ = surface;

        SetColors(surface, device, Rgb(0, 0, 1), 90, Rgb(0, 1, 0));

        byte[][] packets = [.. Enumerable.Range(0, 2).Select(_ => lifx.Receive(x => (TestLifx.GetType(x) == 510) && (FirstColor(x, 8) == BLUE)))];
        packets = [.. packets.OrderBy(x => BinaryPrimitives.ReadUInt16LittleEndian(x.AsSpan(HEADER_SIZE + 5)))];

        CollectionAssert.AreEqual(new ushort[] { 0, 82 }, packets.Select(x => BinaryPrimitives.ReadUInt16LittleEndian(x.AsSpan(HEADER_SIZE + 5))).ToArray());
        CollectionAssert.AreEqual(new byte[] { 82, 18 }, packets.Select(x => x[HEADER_SIZE + 7]).ToArray());

        // Only the last one shows the frame
        CollectionAssert.AreEqual(new byte[] { 0, 1 }, packets.Select(x => x[HEADER_SIZE + 4]).ToArray());

        (ushort, ushort, ushort, ushort)[] colors = [.. TestLifx.ReadColors(packets[0], HEADER_SIZE + 8, 82), .. TestLifx.ReadColors(packets[1], HEADER_SIZE + 8, 18)];
        for (int i = 0; i < colors.Length; i++)
            Assert.AreEqual(i == 90 ? GREEN : BLUE, colors[i], $"Zone {i}");
    }

    [TestMethod]
    public async Task LegacyStripsGetOneMessagePerRunOfAColor()
    {
        using TestLifx lifx = new() { Kind = TestLifxKind.LegacyStrip, ZoneCount = 80 };
        (LifxDeviceProvider _, RGBSurface surface, IRGBDevice device) = await StartAsync(lifx);
        await using RGBSurface _ = surface;

        // First zone, last zone, color and apply of the messages up to the one showing the frame
        List<(int, int, (ushort, ushort, ushort, ushort), int)> ReceiveFrame()
        {
            List<(int, int, (ushort, ushort, ushort, ushort), int Apply)> messages = [];
            do
            {
                byte[] packet = lifx.Receive(x => (TestLifx.GetType(x) == 501) && (FirstColor(x, 2) != RED));
                messages.Add((packet[HEADER_SIZE], packet[HEADER_SIZE + 1], FirstColor(packet, 2), packet[HEADER_SIZE + 14]));
            } while (messages[^1].Apply == 0);

            return messages;
        }

        SetColors(surface, device, Rgb(0, 0, 1));
        CollectionAssert.AreEqual(new[] { (0, 79, BLUE, 1) }, ReceiveFrame());

        SetColors(surface, device, Rgb(0, 0, 1), 40, Rgb(0, 1, 0));
        CollectionAssert.AreEqual(new[] { (0, 39, BLUE, 0), (40, 40, GREEN, 0), (41, 79, BLUE, 1) }, ReceiveFrame());

        SetColors(surface, device, Rgb(0, 0, 1), 79, Rgb(0, 1, 0));
        CollectionAssert.AreEqual(new[] { (0, 78, BLUE, 0), (79, 79, GREEN, 1) }, ReceiveFrame());
    }

    [TestMethod]
    [DataRow(1, 50)]
    [DataRow(3, 150)]
    [DataRow(80, 250)]
    public async Task LegacyStripsAreWrittenLessOften(int zoneCount, int interval)
    {
        using TestLifx lifx = new() { Kind = TestLifxKind.LegacyStrip, ZoneCount = zoneCount };
        FakeTimeProvider time = new();
        LifxDeviceProviderOptions options = Options(time, lifx);
        options.MinUpdateInterval = null;
        await using LifxDeviceProvider provider = new(options);
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);
        IRGBDevice device = provider.Devices.Single();

        SetColors(surface, device, Rgb(1, 0, 0));
        lifx.Receive(x => true);

        SetColors(surface, device, Rgb(0, 0, 1));

        // The loop needs to wait for the interval before the time is moved on, otherwise its timer can start too late
        await Task.Delay(200);
        time.Advance(TimeSpan.FromMilliseconds(interval - 1));
        await Task.Delay(200);
        Assert.IsFalse(lifx.ReceiveAvailable().Any(x => (TestLifx.GetType(x) == 501) && (FirstColor(x, 2) == BLUE)));

        time.Advance(TimeSpan.FromMilliseconds(1));
        lifx.Receive(x => (TestLifx.GetType(x) == 501) && (FirstColor(x, 2) == BLUE));
    }

    [TestMethod]
    public async Task TilesGetOneSet64Each()
    {
        using TestLifx lifx = new() { Kind = TestLifxKind.Matrix, Tiles = [new TestTile(8, 8), new TestTile(8, 8, 1)] };
        (LifxDeviceProvider _, RGBSurface surface, IRGBDevice device) = await StartAsync(lifx);
        await using RGBSurface _ = surface;

        SetColors(surface, device, Rgb(0, 0, 1), 64 + 9, Rgb(0, 1, 0));

        byte[][] packets = [.. Enumerable.Range(0, 2).Select(_ => lifx.Receive(x => (TestLifx.GetType(x) == 715) && (FirstColor(x, 10) == BLUE)))];
        packets = [.. packets.OrderBy(x => x[HEADER_SIZE])];

        // Tile index, length, frame buffer, x, y and width
        CollectionAssert.AreEqual(new byte[] { 0, 1, 0, 0, 0, 8 }, packets[0][HEADER_SIZE..(HEADER_SIZE + 6)]);
        CollectionAssert.AreEqual(new byte[] { 1, 1, 0, 0, 0, 8 }, packets[1][HEADER_SIZE..(HEADER_SIZE + 6)]);
        Assert.AreEqual(GREEN, TestLifx.ReadColor(packets[1], HEADER_SIZE + 10 + (9 * 8)));
        Assert.IsFalse(lifx.ReceiveAvailable().Any(x => TestLifx.GetType(x) == 716));
    }

    [TestMethod]
    public async Task LargeTilesAreShownFromTheirSecondFrameBuffer()
    {
        using TestLifx lifx = new() { Kind = TestLifxKind.Matrix, Tiles = [new TestTile(16, 8)] };
        (LifxDeviceProvider _, RGBSurface surface, IRGBDevice device) = await StartAsync(lifx);
        await using RGBSurface _ = surface;

        SetColors(surface, device, Rgb(0, 0, 1), 5 * 16, Rgb(0, 1, 0));

        byte[][] bands = [.. Enumerable.Range(0, 2).Select(_ => lifx.Receive(x => (TestLifx.GetType(x) == 715) && (FirstColor(x, 10) == BLUE)))];
        bands = [.. bands.OrderBy(x => x[HEADER_SIZE + 4])];

        // Four rows each, written into frame buffer 1
        CollectionAssert.AreEqual(new byte[] { 0, 1, 1, 0, 0, 16 }, bands[0][HEADER_SIZE..(HEADER_SIZE + 6)]);
        CollectionAssert.AreEqual(new byte[] { 0, 1, 1, 0, 4, 16 }, bands[1][HEADER_SIZE..(HEADER_SIZE + 6)]);
        Assert.AreEqual(GREEN, TestLifx.ReadColor(bands[1], HEADER_SIZE + 10 + (16 * 8)));

        // Then the whole tile is copied to the visible frame buffer
        byte[] copy = lifx.Receive(716);
        CollectionAssert.AreEqual(new byte[] { 0, 1, 1, 0, 0, 0, 0, 0, 16, 8, 0, 0, 0, 0, 0 }, copy[HEADER_SIZE..]);
    }

    [TestMethod]
    public async Task LargeTilesWithOneFrameBufferAreWrittenDirectly()
    {
        using TestLifx lifx = new() { Kind = TestLifxKind.Matrix, Tiles = [new TestTile(16, 8, FrameBuffers: 1)] };
        (LifxDeviceProvider _, RGBSurface surface, IRGBDevice device) = await StartAsync(lifx);
        await using RGBSurface _ = surface;

        SetColors(surface, device, Rgb(0, 0, 1));

        byte[][] bands = [.. Enumerable.Range(0, 2).Select(_ => lifx.Receive(x => (TestLifx.GetType(x) == 715) && (FirstColor(x, 10) == BLUE)))];
        Assert.IsTrue(bands.All(x => x[HEADER_SIZE + 2] == 0));
        Assert.IsFalse(lifx.ReceiveAvailable().Any(x => TestLifx.GetType(x) == 716));
    }

    [TestMethod]
    public async Task LightsAreSwitchedOnAndEffectsAreStopped()
    {
        using TestLifx lifx = new() { Kind = TestLifxKind.ExtendedStrip, ZoneCount = 3 };
        await using LifxDeviceProvider provider = new(Options(new FakeTimeProvider(), lifx));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);
        IRGBDevice device = provider.Devices.Single();

        SetColors(surface, device, Rgb(1, 0, 0));

        // On at once, without transition
        byte[] power = lifx.Receive(117);
        CollectionAssert.AreEqual(new byte[] { 255, 255, 0, 0, 0, 0 }, power[HEADER_SIZE..]);

        // The next write repeats it, the first one might have lost packets
        SetColors(surface, device, Rgb(0, 0, 1));
        byte[] effect = lifx.Receive(508);
        Assert.HasCount(HEADER_SIZE + 59, effect);
        Assert.IsTrue(effect[HEADER_SIZE..].All(x => x == 0));
    }

    [TestMethod]
    public async Task LightsAreSwitchedOnWithTheFirstThreeWrites()
    {
        using TestLifx lifx = new();
        await using LifxDeviceProvider provider = new(Options(new FakeTimeProvider(), lifx));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);
        IRGBDevice device = provider.Devices.Single();

        // A single packet can get lost
        void AssertThreeWritesSwitchOn()
        {
            for (int i = 0; i < 3; i++)
            {
                SetColors(surface, device, (i % 2) == 0 ? Rgb(1, 0, 0) : Rgb(0, 1, 0));
                lifx.Receive(117);
            }

            SetColors(surface, device, Rgb(0, 0, 1));
            byte[] next = lifx.Receive(x => (TestLifx.GetType(x) == 117) || (FirstColor(x, 1) == BLUE));
            Assert.AreEqual(102, TestLifx.GetType(next));
        }

        AssertThreeWritesSwitchOn();

        // Taking the control back prepares the devices again
        await provider.ReleaseControlAsync();
        await provider.ResumeControlAsync();
        AssertThreeWritesSwitchOn();
    }

    [TestMethod]
    public async Task TheColorsAreSentAtMostEvery50Milliseconds()
    {
        using TestLifx lifx = new();
        FakeTimeProvider time = new();
        LifxDeviceProviderOptions options = Options(time, lifx);
        options.MinUpdateInterval = null;
        await using LifxDeviceProvider provider = new(options);
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);
        IRGBDevice device = provider.Devices.Single();

        SetColors(surface, device, Rgb(1, 0, 0));
        lifx.Receive(x => true);

        SetColors(surface, device, Rgb(0, 0, 1));
        await Task.Delay(200);
        Assert.IsFalse(lifx.ReceiveAvailable().Any(x => (TestLifx.GetType(x) == 102) && (FirstColor(x, 1) == BLUE)));

        time.Advance(TimeSpan.FromMilliseconds(50));
        lifx.Receive(x => (TestLifx.GetType(x) == 102) && (FirstColor(x, 1) == BLUE));
    }

    [TestMethod]
    public async Task AHeartbeatRepeatsTheColors()
    {
        using TestLifx lifx = new();
        FakeTimeProvider time = new();
        (LifxDeviceProvider _, RGBSurface surface, IRGBDevice device) = await StartAsync(lifx, time);
        await using RGBSurface _ = surface;

        SetColors(surface, device, Rgb(0, 0, 1));
        byte[] frame = lifx.Receive(x => (TestLifx.GetType(x) == 102) && (FirstColor(x, 1) == BLUE));

        lifx.ReceiveAvailable();
        byte[] heartbeat = null;
        await WaitUntilAsync(() => (heartbeat = lifx.ReceiveAvailable().FirstOrDefault(x => TestLifx.GetType(x) == 102)) != null, time, HEARTBEAT_INTERVAL);

        // The same message with another sequence number
        Assert.AreNotEqual(frame[23], heartbeat[23]);
        CollectionAssert.AreEqual(frame[HEADER_SIZE..], heartbeat[HEADER_SIZE..]);
    }

    [TestMethod]
    public async Task TheControlCanBeHandedOver()
    {
        using TestLifx lifx = new();
        await using LifxDeviceProvider provider = new(Options(new FakeTimeProvider(), lifx));

        IRGBDevice device = (await provider.StartAsync()).Devices.Single();

        await provider.ReleaseControlAsync();
        Assert.AreEqual(DeviceConnectionState.Suspended, device.ConnectionState);

        await provider.ResumeControlAsync();
        Assert.AreEqual(DeviceConnectionState.Connected, device.ConnectionState);
    }

    #endregion
}
