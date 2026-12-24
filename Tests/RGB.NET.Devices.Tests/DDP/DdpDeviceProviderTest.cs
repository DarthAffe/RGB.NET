using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.DDP;

namespace RGB.NET.Devices.Tests.DDP;

[TestClass]
public class DdpDeviceProviderTest
{
    #region Constants

    private const string ADDRESS = "127.0.0.1";

    private static readonly TimeSpan POLL_INTERVAL = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan HEARTBEAT_INTERVAL = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan WAIT_TIMEOUT = TimeSpan.FromSeconds(5);

    #endregion

    #region Helper

    private static DdpDeviceProviderOptions Options(FakeTimeProvider time, params DdpDeviceDefinition[] definitions)
        => new()
           {
               DeviceDefinitions = [.. definitions],
               TimeProvider = time,
               Watch = { PollInterval = POLL_INTERVAL, Debounce = TimeSpan.Zero },
               SessionRetry = { Enabled = false }
           };

    private static DdpDeviceDefinition Definition(TestDdpReceiver receiver, int ledCount, int offset = 0, string hostname = ADDRESS)
        => new(hostname, ledCount) { Port = receiver.Port, Offset = offset };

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

    private static void SetColors(RGBSurface surface, IRGBDevice device, Color color, int index = -1, Color other = default)
    {
        Color[] colors = [.. Enumerable.Repeat(color, device.Leds.Count)];
        if (index >= 0)
            colors[index] = other;

        device.Submit(colors);
        surface.Update();
    }

    private static Color Rgb(float r, float g, float b) => new(1, r, g, b);

    #endregion

    #region Tests

    [TestMethod]
    public void TheOptionsAreValidated()
    {
        // The last definition is the invalid one, it is skipped instead of failing the provider
        static void AssertSkipped(string property, params DdpDeviceDefinition[] definitions)
        {
            DdpDeviceProviderOptions options = new() { DeviceDefinitions = [.. definitions] };

            OptionsProblem problem = options.GetProblems().Single();
            Assert.AreSame(definitions[^1], problem.Definition, problem.Message);
            Assert.AreEqual(property, problem.Property, problem.Message);

            using DdpDeviceProvider provider = new(options);
        }

        Assert.ThrowsExactly<ArgumentException>(() => new DdpDeviceProvider(new DdpDeviceProviderOptions { DeviceDefinitions = null! }));
        Assert.ThrowsExactly<ArgumentException>(() => new DdpDeviceProvider(new DdpDeviceProviderOptions { DeviceDefinitions = [null!] }));
        AssertSkipped(nameof(DdpDeviceDefinition.Hostname), new DdpDeviceDefinition("", 3));
        AssertSkipped(nameof(DdpDeviceDefinition.Hostname), new DdpDeviceDefinition("ddp/node", 3));
        AssertSkipped(nameof(DdpDeviceDefinition.Port), new DdpDeviceDefinition("ddp-node", 3) { Port = 0 });
        AssertSkipped(nameof(DdpDeviceDefinition.Port), new DdpDeviceDefinition("ddp-node", 3) { Port = 65536 });
        AssertSkipped(nameof(DdpDeviceDefinition.LedCount), new DdpDeviceDefinition("ddp-node", 0));
        AssertSkipped(nameof(DdpDeviceDefinition.LedCount), new DdpDeviceDefinition("ddp-node", 2049));
        AssertSkipped(nameof(DdpDeviceDefinition.Offset), new DdpDeviceDefinition("ddp-node", 3) { Offset = -1 });
        AssertSkipped(nameof(DdpDeviceDefinition.Offset), new DdpDeviceDefinition("ddp-node", 3) { Offset = int.MaxValue });
        AssertSkipped(nameof(DdpDeviceDefinition.Model), new DdpDeviceDefinition("ddp-node", 3) { Model = null! });

        // The LEDs of two devices on one receiver overlap
        AssertSkipped(nameof(DdpDeviceDefinition.Offset), new DdpDeviceDefinition("ddp-node", 10), new DdpDeviceDefinition("DDP-Node", 5) { Offset = 9 });
        AssertSkipped(nameof(DdpDeviceDefinition.Offset), new DdpDeviceDefinition("ddp-node", 10) { Offset = 5 }, new DdpDeviceDefinition("ddp-node", 10));

        // An invalid definition does not block the LEDs it would use
        DdpDeviceDefinition invalid = new("ddp-node", 10) { Model = null! };
        Assert.AreSame(invalid, new DdpDeviceProviderOptions { DeviceDefinitions = [invalid, new("ddp-node", 10)] }.GetProblems().Single().Definition);

        // Next to each other or on other receivers
        using DdpDeviceProvider provider = new(new DdpDeviceProviderOptions
                                               {
                                                   DeviceDefinitions = [new("ddp-node", 10), new("ddp-node", 5) { Offset = 10 }, new("ddp-node", 10) { Port = 4049 }, new("other", 10)]
                                               });
        Assert.AreEqual("DDP", provider.Name);
        Assert.IsTrue(provider.SupportsControlHandoff);
    }

    [TestMethod]
    public async Task TheDevicesAreLoadedFromTheirDefinitions()
    {
        using TestDdpReceiver receiver = new();
        await using DdpDeviceProvider provider = new(Options(new FakeTimeProvider(),
                                                             Definition(receiver, 3),
                                                             new DdpDeviceDefinition(ADDRESS, 2) { Port = receiver.Port, Offset = 3, DeviceType = RGBDeviceType.LedMatrix, Manufacturer = "Maker", Model = "Shelf" }));

        IRGBDevice[] devices = [.. (await provider.StartAsync()).Devices.OrderBy(x => x.Leds.Count)];

        Assert.AreEqual($"DDP:address:{ADDRESS}:{receiver.Port}:3", devices[0].Id.ToString());
        DdpRGBDeviceInfo info = (DdpRGBDeviceInfo)devices[0].DeviceInfo;
        Assert.AreEqual((RGBDeviceType.LedMatrix, "Maker", "Shelf", "Maker Shelf"), (info.DeviceType, info.Manufacturer, info.Model, info.DeviceName));
        Assert.AreEqual((ADDRESS, receiver.Port, 3), (info.Hostname, info.Port, info.Offset));

        Assert.AreEqual($"DDP:address:{ADDRESS}:{receiver.Port}:0", devices[1].Id.ToString());
        Assert.AreEqual((RGBDeviceType.LedStripe, "Unknown", "Generic DDP-Device"), (devices[1].DeviceInfo.DeviceType, devices[1].DeviceInfo.Manufacturer, devices[1].DeviceInfo.Model));
        CollectionAssert.AreEqual(new[] { LedId.LedStripe1, LedId.LedStripe2, LedId.LedStripe3 }, devices[1].Leds.Select(x => x.Id).ToArray());
    }

    [TestMethod]
    public async Task ADefinitionListedTwiceIsLoadedOnce()
    {
        using TestDdpReceiver receiver = new();
        DdpDeviceDefinition definition = Definition(receiver, 3);
        DdpDeviceProviderOptions options = Options(new FakeTimeProvider(), definition, definition);
        Assert.IsEmpty(options.GetProblems());

        await using DdpDeviceProvider provider = new(options);
        ProviderStartResult result = await provider.StartAsync();

        Assert.HasCount(1, result.Devices);
        Assert.IsEmpty(result.Problems);
    }

    [TestMethod]
    public async Task UnresolvedReceiversAreSkipped()
    {
        using TestDdpReceiver receiver = new();
        FakeTimeProvider time = new();
        TestLogger logger = new();
        // .invalid never resolves
        await using DdpDeviceProvider provider = new(Options(time, Definition(receiver, 3, hostname: "ddp-node.invalid"), Definition(receiver, 3)), logger);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        Assert.AreEqual($"DDP:address:{ADDRESS}:{receiver.Port}:0", result.Devices.Single().Id.ToString());
        Assert.AreEqual(1, logger.Count(19000));

        // Only the first failure is logged
        time.Advance(POLL_INTERVAL);
        await Task.Delay(200);
        time.Advance(POLL_INTERVAL);
        await Task.Delay(200);
        Assert.AreEqual(1, logger.Count(19000));
    }

    [TestMethod]
    public async Task TheColorsAreSentAsOneDdpPacket()
    {
        using TestDdpReceiver receiver = new();
        await using DdpDeviceProvider provider = new(Options(new FakeTimeProvider(), Definition(receiver, 3)));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);
        IRGBDevice device = provider.Devices.Single();

        // The first packet opens the flow to the receiver
        SetColors(surface, device, Rgb(1, 0, 0));
        byte[] first = await receiver.ReceiveAsync(_ => true);

        SetColors(surface, device, Rgb(0, 0, 1), 1, Rgb(0, 1, 0));
        byte[] packet = await receiver.ReceiveAsync(x => TestDdpReceiver.Color(x, 0) == (0, 0, 255));

        // Version 1 with push, the sequence, RGB with 8 bits, the display, offset 0 and 9 bytes
        Assert.AreEqual("41" + $"{packet[1]:x2}" + "0b01" + "00000000" + "0009" + "0000ff" + "00ff00" + "0000ff", Convert.ToHexStringLower(packet));
        Assert.AreEqual((TestDdpReceiver.Sequence(first) % 15) + 1, TestDdpReceiver.Sequence(packet));
    }

    [TestMethod]
    public async Task LongStripsAreSplitIntoSeveralPackets()
    {
        using TestDdpReceiver receiver = new();
        await using DdpDeviceProvider provider = new(Options(new FakeTimeProvider(), Definition(receiver, 500, 10)));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);
        IRGBDevice device = provider.Devices.Single();

        SetColors(surface, device, Rgb(1, 0, 0));
        await receiver.ReceiveAsync(_ => true);

        SetColors(surface, device, Rgb(0, 0, 1), 499, Rgb(0, 1, 0));
        byte[] head = await receiver.ReceiveAsync(x => (TestDdpReceiver.Offset(x) == 10) && (TestDdpReceiver.Color(x, 0) == (0, 0, 255)));
        byte[] tail = await receiver.ReceiveAsync(x => TestDdpReceiver.Offset(x) == 490);

        // Only the last packet shows the frame
        Assert.AreEqual((480, false), (TestDdpReceiver.LedCount(head), TestDdpReceiver.IsPush(head)));
        Assert.AreEqual((20, true), (TestDdpReceiver.LedCount(tail), TestDdpReceiver.IsPush(tail)));
        Assert.AreEqual((0, 255, 0), TestDdpReceiver.Color(tail, 19));
        Assert.AreEqual((0, 0, 255), TestDdpReceiver.Color(tail, 18));
    }

    [TestMethod]
    public async Task DevicesShareAReceiver()
    {
        using TestDdpReceiver receiver = new();
        await using DdpDeviceProvider provider = new(Options(new FakeTimeProvider(), Definition(receiver, 3), Definition(receiver, 2, 3)));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);
        IRGBDevice strip = provider.Devices.Single(x => x.Leds.Count == 3);
        IRGBDevice shelf = provider.Devices.Single(x => x.Leds.Count == 2);

        SetColors(surface, shelf, Rgb(0, 1, 0));
        byte[] packet = await receiver.ReceiveAsync(x => TestDdpReceiver.Offset(x) == 3);
        Assert.AreEqual((2, true), (TestDdpReceiver.LedCount(packet), TestDdpReceiver.IsPush(packet)));
        Assert.IsTrue(TestDdpReceiver.IsAll(packet, 0, 255, 0));

        // The first frame flushed the black strip as well, its packet can still be queued
        SetColors(surface, strip, Rgb(1, 0, 0));
        packet = await receiver.ReceiveAsync(x => (TestDdpReceiver.Offset(x) == 0) && TestDdpReceiver.IsAll(x, 255, 0, 0));
        Assert.AreEqual(3, TestDdpReceiver.LedCount(packet));
    }

    [TestMethod]
    public async Task DevicesOfAReceiverShareItsSequence()
    {
        using TestDdpReceiver receiver = new();
        await using DdpDeviceProvider provider = new(Options(new FakeTimeProvider(), Definition(receiver, 3), Definition(receiver, 2, 3)));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);
        IRGBDevice strip = provider.Devices.Single(x => x.Leds.Count == 3);
        IRGBDevice shelf = provider.Devices.Single(x => x.Leds.Count == 2);

        // The first packets open the flows of both devices to the receiver
        await SendAsync(shelf, 100);
        await SendAsync(strip, 101);

        IRGBDevice[] order = [shelf, shelf, strip, shelf, strip, strip, strip, shelf];
        int previous = await SendAsync(strip, 102);
        for (int i = 0; i < order.Length; i++)
        {
            int sequence = await SendAsync(order[i], (byte)(i + 1));
            Assert.AreEqual((previous % 15) + 1, sequence, $"Packet {i}");
            previous = sequence;
        }

        async Task<int> SendAsync(IRGBDevice device, byte blue)
        {
            SetColors(surface, device, Color.FromRgb(0, 0, blue));
            return TestDdpReceiver.Sequence(await receiver.ReceiveAsync(x => (TestDdpReceiver.LedCount(x) == device.Leds.Count) && TestDdpReceiver.IsAll(x, 0, 0, blue)));
        }
    }

    [TestMethod]
    public async Task ReceiversAreAlsoFoundOverIPv6()
    {
        await using DdpDeviceProvider provider = new(Options(new FakeTimeProvider(), new DdpDeviceDefinition("::1", 3)));

        ProviderStartResult result = await provider.StartAsync();

        Assert.HasCount(1, result.Devices);
        Assert.IsEmpty(result.Problems);
    }

    [TestMethod]
    public async Task AHeartbeatKeepsTheReceiversInRealtimeMode()
    {
        using TestDdpReceiver receiver = new();
        FakeTimeProvider time = new();
        await using DdpDeviceProvider provider = new(Options(time, Definition(receiver, 3)));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);
        IRGBDevice device = provider.Devices.Single();

        SetColors(surface, device, Rgb(0, 0, 1));
        await receiver.ReceiveAsync(x => TestDdpReceiver.IsAll(x, 0, 0, 255));

        receiver.ReceiveAvailable();
        byte[] heartbeat = null;
        await WaitUntilAsync(() => (heartbeat = receiver.ReceiveAvailable().FirstOrDefault()) != null, time, HEARTBEAT_INTERVAL);

        Assert.IsTrue(TestDdpReceiver.IsAll(heartbeat, 0, 0, 255));
    }

    [TestMethod]
    public async Task TheControlCanBeHandedOver()
    {
        using TestDdpReceiver receiver = new();
        await using DdpDeviceProvider provider = new(Options(new FakeTimeProvider(), Definition(receiver, 3)));

        IRGBDevice device = (await provider.StartAsync()).Devices.Single();

        await provider.ReleaseControlAsync();
        Assert.AreEqual(DeviceConnectionState.Suspended, device.ConnectionState);

        await provider.ResumeControlAsync();
        Assert.AreEqual(DeviceConnectionState.Connected, device.ConnectionState);
    }

    #endregion
}
