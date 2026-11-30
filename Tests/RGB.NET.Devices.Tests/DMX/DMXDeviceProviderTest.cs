using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.DMX;
using RGB.NET.Devices.DMX.E131;

namespace RGB.NET.Devices.Tests.DMX;

[TestClass]
public class DMXDeviceProviderTest
{
    #region Constants

    private const string ADDRESS = "127.0.0.1";

    private static readonly Guid CID = Guid.Parse("00112233-4455-6677-8899-aabbccddeeff");

    private static readonly TimeSpan POLL_INTERVAL = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan HEARTBEAT_INTERVAL = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan WAIT_TIMEOUT = TimeSpan.FromSeconds(5);

    private static readonly Range CHANNELS = TestE131Receiver.CHANNELS_OFFSET..;

    #endregion

    #region Helper

    private static E131DMXDeviceDefinition Definition(TestE131Receiver receiver, int firstChannel, int universe = 1, string hostname = ADDRESS)
    {
        E131DMXDeviceDefinition definition = new(hostname) { Port = receiver.Port, Universe = universe, Model = $"Spot {firstChannel}" };
        definition.AddLed(LedId.Custom1, firstChannel, firstChannel + 1, firstChannel + 2);
        return definition;
    }

    private static DMXDeviceProviderOptions Options(FakeTimeProvider time, params E131DMXDeviceDefinition[] definitions)
        => new()
           {
               DeviceDefinitions = [.. definitions],
               Cid = CID,
               TimeProvider = time,
               Watch = { PollInterval = POLL_INTERVAL, Debounce = TimeSpan.Zero },
               SessionRetry = { Enabled = false }
           };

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

    private static void SetColor(RGBSurface surface, IRGBDevice device, Color color)
    {
        device.Submit([.. Enumerable.Repeat(color, device.Leds.Count)]);
        surface.Update();
    }

    private static byte[] Channels(byte[] packet, int first, int count) => packet[(TestE131Receiver.CHANNELS_OFFSET + first)..(TestE131Receiver.CHANNELS_OFFSET + first + count)];

    #endregion

    #region Tests

    [TestMethod]
    public void TheOptionsAreValidated()
    {
        using TestE131Receiver receiver = new();

        Assert.ThrowsExactly<ArgumentException>(() => new DMXDeviceProvider(new DMXDeviceProviderOptions { DeviceDefinitions = null! }));
        Assert.ThrowsExactly<ArgumentException>(() => new DMXDeviceProvider(new DMXDeviceProviderOptions { DeviceDefinitions = [null!] }));
        Assert.ThrowsExactly<ArgumentException>(() => new DMXDeviceProvider(new DMXDeviceProviderOptions { SourceName = null! }));
        Assert.ThrowsExactly<ArgumentException>(() => new DMXDeviceProvider(new DMXDeviceProviderOptions { SourceName = new string('ä', 32) }));
        Assert.ThrowsExactly<ArgumentException>(() => new DMXDeviceProvider(new DMXDeviceProviderOptions { DeviceDefinitions = [new E131DMXDeviceDefinition(ADDRESS)] }));

        foreach (string hostname in new[] { "", " ", "http://dmx", "dmx/node", "dmx node" })
            Assert.ThrowsExactly<ArgumentException>(() => new DMXDeviceProvider(new DMXDeviceProviderOptions { DeviceDefinitions = [Definition(receiver, 0, hostname: hostname)] }), hostname);

        foreach (int port in new[] { 0, -1, 65536 })
        {
            E131DMXDeviceDefinition definition = new(ADDRESS) { Port = port };
            definition.AddLed(LedId.Custom1, 0, 1, 2);
            Assert.ThrowsExactly<ArgumentException>(() => new DMXDeviceProvider(new DMXDeviceProviderOptions { DeviceDefinitions = [definition] }), port.ToString());
        }

        foreach (int universe in new[] { 0, 64000 })
            Assert.ThrowsExactly<ArgumentException>(() => new DMXDeviceProvider(new DMXDeviceProviderOptions { DeviceDefinitions = [Definition(receiver, 0, universe)] }), universe.ToString());

        // devices of one universe can't share channels, devices of different universes can
        Assert.ThrowsExactly<ArgumentException>(() => new DMXDeviceProvider(new DMXDeviceProviderOptions { DeviceDefinitions = [Definition(receiver, 0), Definition(receiver, 2)] }));
        using DMXDeviceProvider provider = new(new DMXDeviceProviderOptions { DeviceDefinitions = [Definition(receiver, 0), Definition(receiver, 3), Definition(receiver, 0, 2), Definition(receiver, 0, hostname: "dmx-node.local")] });
        Assert.AreEqual("DMX", provider.Name);
        Assert.IsTrue(provider.SupportsControlHandoff);
    }

    [TestMethod]
    public void TheLedsAreValidated()
    {
        E131DMXDeviceDefinition definition = new(ADDRESS);

        Assert.ThrowsExactly<ArgumentException>(() => definition.AddLed(LedId.Custom1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => definition.AddLed(LedId.Custom1, -1, 1, 2));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => definition.AddLed(LedId.Custom1, 0, 1, 512));
        Assert.ThrowsExactly<ArgumentException>(() => definition.AddLed(LedId.Custom1, (0, null!)));

        definition.AddLed(LedId.Custom1, 0, 1, 2);
        definition.AddLed(LedId.Custom2, 3, 4, 5);
        definition.AddLed(LedId.Custom1, (511, _ => 1));

        CollectionAssert.AreEqual(new[] { LedId.Custom1, LedId.Custom2 }, definition.Leds.Select(x => x.Id).ToArray());
        Assert.AreEqual(511, definition.Leds[0].Channels.Single().Channel);
    }

    [TestMethod]
    public void ThePacketHasTheLayoutOfTheStandard()
    {
        byte[] packet = E131Packet.Create(CID, "RGB.NET", 0x1234);

        Assert.HasCount(638, packet);

        // the header v3 sent, without CID, source name and universe
        byte[] header = new byte[126];
        foreach ((int index, byte value) in new (int, byte)[] { (1, 0x10), (4, 0x41), (5, 0x53), (6, 0x43), (7, 0x2D), (8, 0x45), (9, 0x31), (10, 0x2E), (11, 0x31), (12, 0x37),
                                                               (16, 0x72), (17, 0x6E), (21, 0x04), (38, 0x72), (39, 0x58), (43, 0x02), (108, 0x64),
                                                               (115, 0x72), (116, 0x0B), (117, 0x02), (118, 0xA1), (122, 0x01), (123, 0x02), (124, 0x01) })
            header[index] = value;

        CollectionAssert.AreEqual(new byte[] { 0x00, 0x11, 0x22, 0x33, 0x44, 0x55, 0x66, 0x77, 0x88, 0x99, 0xAA, 0xBB, 0xCC, 0xDD, 0xEE, 0xFF }, packet[22..38]);
        CollectionAssert.AreEqual("RGB.NET"u8.ToArray(), packet[44..51]);
        CollectionAssert.AreEqual(new byte[] { 0x12, 0x34 }, packet[113..115]);

        packet.AsSpan(22, 16).Clear();
        packet.AsSpan(44, 64).Clear();
        packet.AsSpan(113, 2).Clear();
        CollectionAssert.AreEqual(header, packet[..126]);
        Assert.IsTrue(packet[126..].All(x => x == 0));
    }

    [TestMethod]
    public async Task TheDevicesAreLoaded()
    {
        using TestE131Receiver receiver = new();
        E131DMXDeviceDefinition definition = new(ADDRESS) { Port = receiver.Port, Universe = 2, DeviceType = RGBDeviceType.Speaker, Manufacturer = "Vendor", Model = "Bar" };
        definition.AddLed(LedId.Custom2, 10, 11, 12);
        definition.AddLed(LedId.Custom1, 7, 8, 9);
        await using DMXDeviceProvider provider = new(Options(new FakeTimeProvider(), definition));

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        IRGBDevice device = result.Devices.Single();
        Assert.AreEqual($"DMX:address:127.0.0.1:{receiver.Port}:2:7", device.Id.ToString());
        Assert.IsInstanceOfType<IUnknownDevice>(device);
        Assert.AreEqual(RGBDeviceType.Speaker, device.DeviceInfo.DeviceType);
        Assert.AreEqual("Vendor Bar", device.DeviceInfo.DeviceName);

        E131RGBDeviceInfo info = (E131RGBDeviceInfo)device.DeviceInfo;
        Assert.AreEqual(ADDRESS, info.Hostname);
        Assert.AreEqual(receiver.Port, info.Port);
        Assert.AreEqual(2, info.Universe);

        CollectionAssert.AreEqual(new[] { LedId.Custom2, LedId.Custom1 }, device.Leds.Select(x => x.Id).ToArray());
        CollectionAssert.AreEqual(new[] { new Point(0, 0), new Point(10, 0) }, device.Leds.Select(x => x.Location).ToArray());
    }

    [TestMethod]
    public async Task TheOptionsAreCopied()
    {
        using TestE131Receiver receiver = new();
        E131DMXDeviceDefinition definition = Definition(receiver, 0);
        DMXDeviceProviderOptions options = Options(new FakeTimeProvider(), definition);
        await using DMXDeviceProvider provider = new(options);

        options.DeviceDefinitions.Add(Definition(receiver, 3));
        definition.AddLed(LedId.Custom2, 6, 7, 8);
        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(1, result.Devices.Single().Leds.Count);
    }

    [TestMethod]
    public async Task TheDevicesOfAUniverseAreSentInOnePacket()
    {
        using TestE131Receiver receiver = new();
        E131DMXDeviceDefinition bar = Definition(receiver, 3);
        bar.AddLed(LedId.Custom2, (6, c => c.R8), (7, _ => 42));
        DMXDeviceProviderOptions options = Options(new FakeTimeProvider(), Definition(receiver, 0), bar);
        options.SourceName = "Test";
        await using DMXDeviceProvider provider = new(options);
        await using RGBSurface surface = new();
        await surface.AddProviderAsync(provider);

        IRGBDevice spot = provider.Devices.Single(x => x.DeviceInfo.Model == "Spot 0");
        IRGBDevice other = provider.Devices.Single(x => x.DeviceInfo.Model == "Spot 3");

        SetColor(surface, spot, Rgb(1, 0, 0));
        await receiver.ReceiveAsync();

        spot.Submit([Rgb(0, 0, 1)]);
        other.Submit([Rgb(0, 1, 0), Rgb(1, 1, 1)]);
        surface.Update();

        byte[] packet = await receiver.ReceiveAsync(x => (TestE131Receiver.Channel(x, 2) == 255) && (TestE131Receiver.Channel(x, 4) == 255));

        CollectionAssert.AreEqual(new byte[] { 0, 0, 255, 0, 255, 0, 255, 42, 0 }, Channels(packet, 0, 9));
        CollectionAssert.AreEqual(CID.ToByteArray(true), packet[22..38]);
        CollectionAssert.AreEqual("Test\0"u8.ToArray(), packet[44..49]);
        Assert.AreEqual(1, TestE131Receiver.Universe(packet));
        Assert.IsFalse(TestE131Receiver.IsTerminated(packet));
    }

    [TestMethod]
    public async Task EveryUniverseHasItsOwnPacket()
    {
        using TestE131Receiver receiver = new();
        await using DMXDeviceProvider provider = new(Options(new FakeTimeProvider(), Definition(receiver, 0), Definition(receiver, 0, 2)));
        await using RGBSurface surface = new();
        await surface.AddProviderAsync(provider);

        IRGBDevice first = provider.Devices.Single(x => ((E131RGBDeviceInfo)x.DeviceInfo).Universe == 1);
        IRGBDevice second = provider.Devices.Single(x => ((E131RGBDeviceInfo)x.DeviceInfo).Universe == 2);

        SetColor(surface, first, Rgb(1, 0, 0));
        await receiver.ReceiveAsync();

        // the first update flushed the second universe as well, so it's told apart by its color
        SetColor(surface, second, Rgb(0, 0, 1));
        byte[] packet = await receiver.ReceiveAsync(x => TestE131Receiver.Channel(x, 2) == 255);

        Assert.AreEqual(2, TestE131Receiver.Universe(packet));
        CollectionAssert.AreEqual(new byte[] { 0, 0, 255 }, Channels(packet, 0, 3));
    }

    [TestMethod]
    public async Task TheSequenceNumberCountsUp()
    {
        using TestE131Receiver receiver = new();
        await using DMXDeviceProvider provider = new(Options(new FakeTimeProvider(), Definition(receiver, 0)));
        await using RGBSurface surface = new();
        await surface.AddProviderAsync(provider);

        IRGBDevice device = provider.Devices.Single();
        SetColor(surface, device, Rgb(1, 0, 0));
        byte[] first = await receiver.ReceiveAsync();

        SetColor(surface, device, Rgb(0, 1, 0));
        byte[] second = await receiver.ReceiveAsync(x => TestE131Receiver.Channel(x, 1) == 255);

        Assert.IsGreaterThan(first[111], second[111]);
    }

    [TestMethod]
    public async Task AHeartbeatKeepsTheReceiversListening()
    {
        using TestE131Receiver receiver = new();
        FakeTimeProvider time = new();
        await using DMXDeviceProvider provider = new(Options(time, Definition(receiver, 0)));
        await using RGBSurface surface = new();
        await surface.AddProviderAsync(provider);

        SetColor(surface, provider.Devices.Single(), Rgb(0, 1, 0));
        byte[] frame = await receiver.ReceiveAsync();

        await WaitUntilAsync(() => receiver.HasPacket, time, HEARTBEAT_INTERVAL);

        byte[] heartbeat = await receiver.ReceiveAsync();
        CollectionAssert.AreEqual(frame[CHANNELS], heartbeat[CHANNELS]);
    }

    [TestMethod]
    public async Task TheUniversesAreTerminatedWhenTheControlIsReleased()
    {
        using TestE131Receiver receiver = new();
        await using DMXDeviceProvider provider = new(Options(new FakeTimeProvider(), Definition(receiver, 0)));
        await using RGBSurface surface = new();
        await surface.AddProviderAsync(provider);

        IRGBDevice device = provider.Devices.Single();
        SetColor(surface, device, Rgb(1, 0, 0));
        await receiver.ReceiveAsync();

        await provider.ReleaseControlAsync();
        Assert.AreEqual(DeviceConnectionState.Suspended, device.ConnectionState);

        for (int i = 0; i < 3; i++)
            await receiver.ReceiveAsync(TestE131Receiver.IsTerminated);

        // suspended devices aren't sent
        SetColor(surface, device, Rgb(0, 1, 0));
        await Task.Delay(100);
        Assert.IsFalse(receiver.HasPacket);

        await provider.ResumeControlAsync();
        Assert.AreEqual(DeviceConnectionState.Connected, device.ConnectionState);

        SetColor(surface, device, Rgb(0, 0, 1));
        byte[] packet = await receiver.ReceiveAsync(x => TestE131Receiver.Channel(x, 2) == 255);
        Assert.IsFalse(TestE131Receiver.IsTerminated(packet));
    }

    [TestMethod]
    public async Task TheUniversesAreTerminatedWhenTheProviderStops()
    {
        using TestE131Receiver receiver = new();
        await using DMXDeviceProvider provider = new(Options(new FakeTimeProvider(), Definition(receiver, 0)));
        await using RGBSurface surface = new();
        await surface.AddProviderAsync(provider);

        SetColor(surface, provider.Devices.Single(), Rgb(1, 0, 0));
        await receiver.ReceiveAsync();

        await provider.StopAsync();

        byte[] packet = await receiver.ReceiveAsync(TestE131Receiver.IsTerminated);
        Assert.AreEqual(1, TestE131Receiver.Universe(packet));
    }

    [TestMethod]
    public async Task HostNamesAreResolvedUntilTheyAnswer()
    {
        using TestE131Receiver receiver = new();
        FakeTimeProvider time = new();
        int resolves = 0;
        bool isResolvable = false;
        await using DMXDeviceProvider provider = new(Options(time, Definition(receiver, 0, hostname: "dmx-node.local")), null, Resolve);
        await using RGBSurface surface = new();
        await surface.AddProviderAsync(provider);

        Assert.IsEmpty(provider.Devices);

        Volatile.Write(ref isResolvable, true);
        await WaitUntilAsync(() => provider.Devices.Length == 1, time, POLL_INTERVAL);

        IRGBDevice device = provider.Devices.Single();
        Assert.AreEqual($"DMX:address:dmx-node.local:{receiver.Port}:1:0", device.Id.ToString());

        SetColor(surface, device, Rgb(0, 1, 0));
        CollectionAssert.AreEqual(new byte[] { 0, 255, 0 }, Channels(await receiver.ReceiveAsync(), 0, 3));

        // a receiver that doesn't resolve anymore is disconnected and comes back as the same device
        Volatile.Write(ref isResolvable, false);
        await WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Disconnected, time, POLL_INTERVAL);

        Volatile.Write(ref isResolvable, true);
        await WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Connected, time, POLL_INTERVAL);
        Assert.AreSame(device, provider.Devices.Single());
        Assert.IsGreaterThan(2, Volatile.Read(ref resolves));

        ValueTask<IPAddress> Resolve(string hostname, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref resolves);
            Assert.AreEqual("dmx-node.local", hostname);

            return Volatile.Read(ref isResolvable) ? ValueTask.FromResult(IPAddress.Loopback) : ValueTask.FromException<IPAddress>(new SocketException((int)SocketError.HostNotFound));
        }
    }

    #endregion
}
