using System;
using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.Nanoleaf;

namespace RGB.NET.Devices.Tests.Nanoleaf;

[TestClass]
public class NanoleafDeviceProviderTest
{
    #region Constants

    private static readonly TimeSpan REQUEST_TIMEOUT = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan POLL_INTERVAL = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan HEARTBEAT_INTERVAL = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan WAIT_TIMEOUT = TimeSpan.FromSeconds(5);

    private const string API = $"/api/v1/{TestNanoleaf.AUTH_TOKEN}";

    #endregion

    #region Helper

    private static NanoleafDeviceProviderOptions Options(FakeTimeProvider time, params NanoleafDeviceDefinition[] definitions)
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

    private static NanoleafDeviceProviderOptions Options(FakeTimeProvider time, params TestNanoleaf[] devices)
        => Options(time, [.. devices.Select(x => new NanoleafDeviceDefinition(x.Address, TestNanoleaf.AUTH_TOKEN))]);

    // The fake time is moved on while waiting to let polls and heartbeats happen
    private static async Task WaitUntilAsync(Func<bool> condition, FakeTimeProvider time, TimeSpan step)
    {
        DateTime end = DateTime.UtcNow + WAIT_TIMEOUT;
        while (!condition())
        {
            if (DateTime.UtcNow > end) throw new AssertFailedException("The condition was not met in time.");

            time?.Advance(step);
            await Task.Delay(10);
        }
    }

    private static Task WaitUntilAsync(Func<bool> condition) => WaitUntilAsync(condition, null, TimeSpan.Zero);

    private static Color Rgb(float r, float g, float b) => new(1, r, g, b);

    private static void SetColors(RGBSurface surface, IRGBDevice device, Color color, int index = -1, Color other = default)
    {
        Color[] colors = [.. Enumerable.Repeat(color, device.Leds.Count)];
        if (index >= 0)
            colors[index] = other;

        device.Submit(colors);
        surface.Update();
    }

    private static async Task<(NanoleafDeviceProvider Provider, RGBSurface Surface, IRGBDevice Device)> StartAsync(TestNanoleaf nanoleaf, FakeTimeProvider time = null,
                                                                                                                  NanoleafDeviceProviderOptions options = null)
    {
        time ??= new FakeTimeProvider();
        NanoleafDeviceProvider provider = new(options ?? Options(time, nanoleaf));
        RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider, x => x.OwnsProvider = true);

        // The colors are sent once the external control is started, the heartbeat repeats them if the first frame on the new flow got lost
        IRGBDevice device = provider.Devices.Single();
        SetColors(surface, device, Rgb(1, 0, 0));

        bool isRed = false;
        await WaitUntilAsync(() => isRed |= nanoleaf.ReceiveAvailable().Any(x => TestNanoleaf.IsAll(x, 255, 0, 0)), time, HEARTBEAT_INTERVAL);

        return (provider, surface, device);
    }

    private static NanoleafPanelLayout Layout(int globalOrientation, params (int Id, float X, float Y, float Orientation, int ShapeType)[] panels)
        => new()
           {
               GlobalOrientation = new NanoleafLevel { Value = globalOrientation },
               Layout = new NanoleafLayout { PositionData = [.. panels.Select(x => new NanoleafPanelPosition { PanelId = x.Id, X = x.X, Y = x.Y, Orientation = x.Orientation, ShapeType = x.ShapeType })] }
           };

    #endregion

    #region Tests

    [TestMethod]
    public void TheOptionsAreValidated()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new NanoleafDeviceProvider(new NanoleafDeviceProviderOptions { DeviceDefinitions = null! }));
        Assert.ThrowsExactly<ArgumentException>(() => new NanoleafDeviceProvider(new NanoleafDeviceProviderOptions { DeviceDefinitions = [null!] }));
        Assert.ThrowsExactly<ArgumentException>(() => new NanoleafDeviceProvider(new NanoleafDeviceProviderOptions { RequestTimeout = TimeSpan.Zero }));

        // Invalid definitions are skipped instead of failing the provider
        static void AssertSkipped(NanoleafDeviceDefinition definition, string property)
        {
            NanoleafDeviceProviderOptions options = new() { DeviceDefinitions = [new("nanoleaf.local", "token"), definition] };

            OptionsProblem problem = options.GetProblems().Single();
            Assert.AreSame(definition, problem.Definition, problem.Message);
            Assert.AreEqual(property, problem.Property, problem.Message);

            using NanoleafDeviceProvider provider = new(options);
        }

        foreach (string address in new[] { "", " ", "http://nanoleaf", "nanoleaf/x", "nanoleaf?x", "user@nanoleaf", "nanoleaf:port", "nanoleaf:0", "[fe80::1]", "[fe80::1]:16021" })
            AssertSkipped(new NanoleafDeviceDefinition(address, TestNanoleaf.AUTH_TOKEN), nameof(NanoleafDeviceDefinition.Address));

        foreach (string token in new[] { null, "", " " })
            AssertSkipped(new NanoleafDeviceDefinition("nanoleaf.local", token), nameof(NanoleafDeviceDefinition.AuthToken));

        using NanoleafDeviceProvider provider = new(new NanoleafDeviceProviderOptions { DeviceDefinitions = [new("nanoleaf.local", "token"), new("192.168.0.42:16022", "token")] });
        Assert.AreEqual("Nanoleaf", provider.Name);
        Assert.IsTrue(provider.SupportsControlHandoff);
    }

    [TestMethod]
    public void AddressesDefaultToThePortOfTheApi()
    {
        Assert.IsTrue(NanoleafAPI.TryGetBaseAddress("nanoleaf.local", out Uri baseAddress));
        Assert.AreEqual("http://nanoleaf.local:16021/api/v1/", baseAddress.AbsoluteUri);

        Assert.IsTrue(NanoleafAPI.TryGetBaseAddress("192.168.0.42:8080", out baseAddress));
        Assert.AreEqual("http://192.168.0.42:8080/api/v1/", baseAddress.AbsoluteUri);

        // The token is a part of the path
        Assert.AreEqual("http://192.168.0.42:8080/api/v1/a%2Fb/", NanoleafAPI.GetApiAddress(baseAddress, "a/b").AbsoluteUri);
    }

    [TestMethod]
    public void TheFrameHasTheLayoutOfTheDocs()
    {
        byte[] frame = NanoleafFrame.Create([374, 651, 235]);

        // The panels fade to the new color within 100 ms
        for (int i = 0; i < 3; i++)
            Assert.AreEqual(1, BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(NanoleafFrame.HEADER_SIZE + (i * NanoleafFrame.PANEL_SIZE) + NanoleafFrame.TRANSITION_TIME_OFFSET)));

        // The example of the external control in the Open API, its rows are the bytes, so "1 118" is panel 374
        (byte R, byte G, byte B, ushort TransitionTime)[] panels = [(255, 0, 255, 12), (255, 255, 0, 128), (0, 255, 255, 451)];
        for (int i = 0; i < panels.Length; i++)
        {
            int offset = NanoleafFrame.GetColorOffset(i);
            (frame[offset], frame[offset + 1], frame[offset + 2]) = (panels[i].R, panels[i].G, panels[i].B);
            BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(NanoleafFrame.HEADER_SIZE + (i * NanoleafFrame.PANEL_SIZE) + NanoleafFrame.TRANSITION_TIME_OFFSET), panels[i].TransitionTime);
        }

        Assert.AreEqual("0003" + "0176ff00ff00000c" + "028bffff00000080" + "00eb00ffff0001c3", Convert.ToHexStringLower(frame));
    }

    [TestMethod]
    public void TheStreamGoesToTheEndpointTheDeviceNames()
    {
        // The answer of Light Panels in the Open API
        Assert.AreEqual(new IPEndPoint(IPAddress.Parse("192.168.2.231"), 60222),
                        NanoleafAPI.ReadStreamEndPoint("""{"streamControlIpAddr":"192.168.2.231","streamControlPort":60222,"streamControlProtocol":"udp"}"""u8));

        // The later devices answer without a body
        Assert.IsNull(NanoleafAPI.ReadStreamEndPoint(""u8));
        Assert.IsNull(NanoleafAPI.ReadStreamEndPoint(" \r\n"u8));
        Assert.IsNull(NanoleafAPI.ReadStreamEndPoint("OK"u8));
        Assert.IsNull(NanoleafAPI.ReadStreamEndPoint("{}"u8));
        Assert.IsNull(NanoleafAPI.ReadStreamEndPoint("""{"streamControlIpAddr":"fe80::1","streamControlPort":60222}"""u8));
        Assert.IsNull(NanoleafAPI.ReadStreamEndPoint("""{"streamControlIpAddr":"192.168.2.231","streamControlPort":0}"""u8));
    }

    [TestMethod]
    public void ThePanelsArePlacedAsInTheApp()
    {
        // The two triangles of the Light Panels example in the Open API, they share an edge
        ImmutableArray<NanoleafPanel> panels = NanoleafPanel.FromLayout(Layout(0, (107, -74, 43, 180, 0), (114, -149, 0, 360, 0)), 1024, out int litCount);

        Assert.AreEqual(2, litCount);
        CollectionAssert.AreEqual(new[] { 107, 114 }, panels.Select(x => x.PanelId).ToArray());

        // Pointing down to the right of the one pointing up, a little lower as the coordinates of the example are rounded
        Assert.AreEqual(new Point(75, 0.3f), panels[0].Location);
        Assert.AreEqual(new Size(150, 129.9f), panels[0].Size);
        Assert.AreEqual(Shape.Custom, panels[0].Shape);
        Assert.AreEqual("M 0.5,1 L 1,0 L 0,0 Z", panels[0].ShapeData);

        Assert.AreEqual(new Point(0, 0), panels[1].Location);
        Assert.AreEqual(new Size(150, 129.9f), panels[1].Size);
        Assert.AreEqual("M 0.5,0 L 0,1 L 1,1 Z", panels[1].ShapeData);
    }

    [TestMethod]
    public void OnlyLitPanelsHaveLeds()
    {
        // A Shapes controller, a shape newer than the provider and a square
        ImmutableArray<NanoleafPanel> panels = NanoleafPanel.FromLayout(Layout(0, (5, 0, 0, 0, 12), (7, 200, 0, 0, 99), (3, 0, 0, 0, 2)), 1024, out int litCount);

        Assert.AreEqual(2, litCount);
        CollectionAssert.AreEqual(new[] { 3, 7 }, panels.Select(x => x.PanelId).ToArray());
        Assert.AreEqual("M 1,0 L 0,0 L 0,1 L 1,1 Z", panels[0].ShapeData);

        Assert.AreEqual(Shape.Circle, panels[1].Shape);
        Assert.IsNull(panels[1].ShapeData);
        Assert.AreEqual(new Point(200, 0), panels[1].Location);
        Assert.AreEqual(new Size(100, 100), panels[1].Size);

        // The first panels by id are kept
        panels = NanoleafPanel.FromLayout(Layout(0, (5, 0, 0, 0, 12), (7, 200, 0, 0, 99), (3, 0, 0, 0, 2)), 1, out litCount);
        Assert.AreEqual(2, litCount);
        CollectionAssert.AreEqual(new[] { 3 }, panels.Select(x => x.PanelId).ToArray());
    }

    [TestMethod]
    public void TheGlobalOrientationRotatesTheLayout()
    {
        // Two squares side by side, turned a quarter counter clockwise in the app
        ImmutableArray<NanoleafPanel> panels = NanoleafPanel.FromLayout(Layout(90, (10, 50, 50, 0, 2), (20, 150, 50, 0, 2)), 1024, out _);

        Assert.AreEqual(new Point(0, 100), panels[0].Location);
        Assert.AreEqual(new Point(0, 0), panels[1].Location);
        Assert.AreEqual(new Size(100, 100), panels[1].Size);
    }

    [TestMethod]
    public async Task TheDeviceIsLoadedFromItsInfo()
    {
        await using TestNanoleaf nanoleaf = new();
        await using NanoleafDeviceProvider provider = new(Options(new FakeTimeProvider(), nanoleaf));

        IRGBDevice device = (await provider.StartAsync()).Devices.Single();
        NanoleafRGBDeviceInfo info = (NanoleafRGBDeviceInfo)device.DeviceInfo;

        Assert.AreEqual(new DeviceId("Nanoleaf", "serial:S18374A0015"), device.Id);
        Assert.AreEqual(RGBDeviceType.Art, info.DeviceType);
        Assert.AreEqual("Nanoleaf", info.Manufacturer);
        Assert.AreEqual("Canvas", info.Model);
        Assert.AreEqual("Nanoleaf Canvas", info.DeviceName);
        Assert.AreEqual(nanoleaf.Address, info.Address);
        Assert.AreEqual("S18374A0015", info.SerialNumber);
        Assert.AreEqual("NL29", info.ModelNumber);
        Assert.AreEqual("9.2.4", info.FirmwareVersion);

        CollectionAssert.AreEqual(new[] { LedId.Custom1, LedId.Custom2, LedId.Custom3 }, device.Leds.Select(x => x.Id).ToArray());
        CollectionAssert.AreEqual(new[] { new Point(0, 0), new Point(100, 0), new Point(200, 0) }, device.Leds.Select(x => x.Location).ToArray());
        Assert.IsTrue(device.Leds.All(x => (x.Size == new Size(100, 100)) && (x.Shape == Shape.Custom)));
    }

    [TestMethod]
    public async Task ASerialNumberWithControlCharactersIsNotTheKey()
    {
        await using TestNanoleaf nanoleaf = new() { SerialNumber = "S18374\u0001" };
        await using NanoleafDeviceProvider provider = new(Options(new FakeTimeProvider(), nanoleaf));

        IRGBDevice device = (await provider.StartAsync()).Devices.Single();

        Assert.AreEqual(new DeviceId("Nanoleaf", $"address:{nanoleaf.Address}"), device.Id);
        Assert.IsNull(((NanoleafRGBDeviceInfo)device.DeviceInfo).SerialNumber);
    }

    [TestMethod]
    public async Task TheDefinitionOverridesTheNames()
    {
        await using TestNanoleaf nanoleaf = new();
        await using NanoleafDeviceProvider provider = new(Options(new FakeTimeProvider(), new NanoleafDeviceDefinition(nanoleaf.Address, TestNanoleaf.AUTH_TOKEN, "Maker", "Wall")));

        IRGBDeviceInfo info = (await provider.StartAsync()).Devices.Single().DeviceInfo;

        Assert.AreEqual(("Maker", "Wall"), (info.Manufacturer, info.Model));
    }

    [TestMethod]
    public async Task TheOptionsAreCopied()
    {
        await using TestNanoleaf nanoleaf = new();
        NanoleafDeviceProviderOptions options = Options(new FakeTimeProvider(), nanoleaf);
        await using NanoleafDeviceProvider provider = new(options);

        options.DeviceDefinitions.Clear();

        Assert.HasCount(1, (await provider.StartAsync()).Devices);
    }

    [TestMethod]
    public async Task DevicesThatDoNotAcceptTheTokenAreSkipped()
    {
        await using TestNanoleaf nanoleaf = new();
        FakeTimeProvider time = new();
        TestLogger logger = new();
        await using NanoleafDeviceProvider provider = new(Options(time, new NanoleafDeviceDefinition(nanoleaf.Address, "wrong")), logger);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        Assert.IsEmpty(result.Devices);
        Assert.AreEqual(1, logger.Count(18000));

        // Only the first failure is logged
        int requests = nanoleaf.Requests.Count;
        await WaitUntilAsync(() => nanoleaf.Requests.Count > (requests + 1), time, POLL_INTERVAL);
        Assert.AreEqual(1, logger.Count(18000));
        Assert.AreEqual(System.Net.HttpStatusCode.Unauthorized, ((System.Net.Http.HttpRequestException)logger.Entries.First(x => x.EventId == 18000).Exception).StatusCode);
    }

    [TestMethod]
    public async Task ADeviceConfiguredTwiceIsLoadedOnce()
    {
        await using TestNanoleaf nanoleaf = new();
        // The same device at another address, like its host name next to its IP, tells the same serial number
        await using TestNanoleaf again = new();
        TestLogger logger = new();
        await using NanoleafDeviceProvider provider = new(Options(new FakeTimeProvider(), nanoleaf, again), logger);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(nanoleaf.Address, ((NanoleafRGBDeviceInfo)result.Devices.Single().DeviceInfo).Address);
        Assert.AreEqual(1, logger.Count(18001));
    }

    [TestMethod]
    public async Task TheExternalControlIsStartedBeforeTheColorsAreStreamed()
    {
        await using TestNanoleaf nanoleaf = new();
        (NanoleafDeviceProvider _, RGBSurface surface, IRGBDevice device) = await StartAsync(nanoleaf);
        await using RGBSurface _ = surface;

        TestRequest[] puts = [.. nanoleaf.Requests.Where(x => x.Method == "PUT")];
        Assert.HasCount(2, puts);
        Assert.AreEqual(new TestRequest("PUT", $"{API}/state", """{"on":{"value":true}}"""), puts[0]);
        Assert.AreEqual(new TestRequest("PUT", $"{API}/effects", """{"write":{"command":"display","animType":"extControl","extControlVersion":"v2"}}"""), puts[1]);
        Assert.IsTrue(nanoleaf.IsStreaming);

        SetColors(surface, device, Rgb(0, 0, 1), 1, Rgb(0, 1, 0));
        byte[] frame = nanoleaf.Receive(x => TestNanoleaf.ReadFrame(x)[0].B == 255);

        CollectionAssert.AreEqual(new (int, byte, byte, byte, byte, int)[] { (10, 0, 0, 255, 0, 1), (20, 0, 255, 0, 0, 1), (30, 0, 0, 255, 0, 1) }, TestNanoleaf.ReadFrame(frame));
    }

    [TestMethod]
    public async Task WithoutANamedEndpointTheStreamGoesToTheDevicePort()
    {
        UdpClient stream;
        try
        {
            stream = new UdpClient(new IPEndPoint(IPAddress.Loopback, NanoleafAPI.STREAM_PORT));
        }
        catch (SocketException ex) when (ex.SocketErrorCode == SocketError.AddressAlreadyInUse)
        {
            Assert.Inconclusive("The stream port is used by another application.");
            return;
        }

        using UdpClient _ = stream;
        await using TestNanoleaf nanoleaf = new() { NamesStreamEndPoint = false };
        await using NanoleafDeviceProvider provider = new(Options(new FakeTimeProvider(), nanoleaf));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);
        IRGBDevice device = provider.Devices.Single();

        await WaitUntilAsync(() => nanoleaf.IsStreaming);
        SetColors(surface, device, Rgb(1, 0, 0));

        using System.Threading.CancellationTokenSource cts = new(WAIT_TIMEOUT);
        byte[] frame = (await stream.ReceiveAsync(cts.Token)).Buffer;
        Assert.HasCount(3, TestNanoleaf.ReadFrame(frame));
    }

    [TestMethod]
    public async Task ADeviceThatIsOffIsSwitchedOnAndOffAgain()
    {
        await using TestNanoleaf nanoleaf = new() { IsOn = false };
        (NanoleafDeviceProvider _, RGBSurface surface, IRGBDevice _) = await StartAsync(nanoleaf);

        Assert.IsTrue(nanoleaf.IsOn);

        await surface.DisposeAsync();

        Assert.IsFalse(nanoleaf.IsOn);
        Assert.IsFalse(nanoleaf.IsStreaming);
        Assert.AreEqual("Northern Lights", nanoleaf.Effect);

        // Selecting the effect could switch it on
        TestRequest[] puts = [.. nanoleaf.Requests.Where(x => x.Method == "PUT")];
        Assert.AreEqual(new TestRequest("PUT", $"{API}/effects", """{"select":"Northern Lights"}"""), puts[^2]);
        Assert.AreEqual(new TestRequest("PUT", $"{API}/state", """{"on":{"value":false}}"""), puts[^1]);
    }

    [TestMethod]
    public async Task TheEffectIsShownAgainWhileTheControlIsReleased()
    {
        await using TestNanoleaf nanoleaf = new();
        (NanoleafDeviceProvider provider, RGBSurface surface, IRGBDevice device) = await StartAsync(nanoleaf);
        await using RGBSurface _ = surface;

        await provider.ReleaseControlAsync();

        Assert.AreEqual(DeviceConnectionState.Suspended, device.ConnectionState);
        Assert.IsFalse(nanoleaf.IsStreaming);
        Assert.AreEqual("Northern Lights", nanoleaf.Effect);

        // Another application selects an effect, it is the one shown after the next release
        nanoleaf.Effect = "Flames";
        await provider.ResumeControlAsync();

        Assert.AreEqual(DeviceConnectionState.Connected, device.ConnectionState);
        Assert.IsTrue(nanoleaf.IsStreaming);
        SetColors(surface, device, Rgb(0, 0, 1));
        nanoleaf.Receive(x => TestNanoleaf.IsAll(x, 0, 0, 255));

        await provider.ReleaseControlAsync();
        Assert.AreEqual("Flames", nanoleaf.Effect);
    }

    [TestMethod]
    public async Task TheColorIsSetAgainWhenTheProviderStops()
    {
        await using TestNanoleaf temperature = new() { Effect = "*Solid*", ColorMode = "ct", ColorTemperature = 2700 };
        await using TestNanoleaf hue = new() { Effect = "*Solid*", ColorMode = "hs", Hue = 120, Saturation = 80 };

        foreach (TestNanoleaf nanoleaf in new[] { temperature, hue })
        {
            (NanoleafDeviceProvider _, RGBSurface surface, IRGBDevice _) = await StartAsync(nanoleaf);
            await surface.DisposeAsync();
            Assert.IsFalse(nanoleaf.IsStreaming);
        }

        Assert.AreEqual(new TestRequest("PUT", $"{API}/state", """{"ct":{"value":2700}}"""), temperature.Requests.Last());
        Assert.AreEqual(new TestRequest("PUT", $"{API}/state", """{"hue":{"value":120},"sat":{"value":80}}"""), hue.Requests.Last());
    }

    [TestMethod]
    public async Task AFailedStartIsTriedAgainWithThePoll()
    {
        await using TestNanoleaf nanoleaf = new() { ExternalControlFailures = 1 };
        FakeTimeProvider time = new();
        TestLogger logger = new();
        await using NanoleafDeviceProvider provider = new(Options(time, nanoleaf), logger);
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);
        IRGBDevice device = provider.Devices.Single();

        await WaitUntilAsync(() => logger.Count(18003) == 1);
        Assert.IsFalse(nanoleaf.IsStreaming);

        await WaitUntilAsync(() => nanoleaf.IsStreaming, time, POLL_INTERVAL);
        SetColors(surface, device, Rgb(1, 0, 0));
        nanoleaf.Receive(x => TestNanoleaf.IsAll(x, 255, 0, 0));

        Assert.AreEqual(1, logger.Count(18003));
    }

    [TestMethod]
    public async Task WithoutWatchingAFailedStartIsTriedAgainAfterADelay()
    {
        await using TestNanoleaf nanoleaf = new() { ExternalControlFailures = 2 };
        FakeTimeProvider time = new();
        TestLogger logger = new();
        NanoleafDeviceProviderOptions options = Options(time, nanoleaf);
        options.Watch.Enabled = false;
        await using NanoleafDeviceProvider provider = new(options, logger);
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);

        // The delay grows, 1 and 2 seconds by default
        await WaitUntilAsync(() => logger.Count(18003) == 1);
        await Task.Delay(100);
        time.Advance(TimeSpan.FromSeconds(1));
        await WaitUntilAsync(() => nanoleaf.ExternalControlStarts == 2);
        await Task.Delay(100);
        time.Advance(TimeSpan.FromSeconds(1));
        await Task.Delay(100);
        Assert.AreEqual(2, nanoleaf.ExternalControlStarts);

        time.Advance(TimeSpan.FromSeconds(1));
        await WaitUntilAsync(() => nanoleaf.IsStreaming);
        SetColors(surface, provider.Devices.Single(), Rgb(1, 0, 0));
        nanoleaf.Receive(x => TestNanoleaf.IsAll(x, 255, 0, 0));

        Assert.AreEqual(1, logger.Count(18003));
    }

    [TestMethod]
    [DataRow("*ExtControl*")]
    [DataRow("*Dynamic*")]
    public async Task AnEffectPickedInTheAppIsReplacedByTheStream(string streamingEffect)
    {
        await using TestNanoleaf nanoleaf = new() { StreamingEffect = streamingEffect };
        FakeTimeProvider time = new();
        (NanoleafDeviceProvider provider, RGBSurface surface, IRGBDevice device) = await StartAsync(nanoleaf, time);
        await using RGBSurface _ = surface;

        // What the device names while it streams is not picked
        int polls = nanoleaf.GetRequests("GET", $"{API}/").Length;
        await WaitUntilAsync(() => nanoleaf.GetRequests("GET", $"{API}/").Length > (polls + 3), time, POLL_INTERVAL);
        Assert.AreEqual(1, nanoleaf.ExternalControlStarts);

        nanoleaf.PickEffect("Flames");
        await WaitUntilAsync(() => nanoleaf.IsStreaming, time, POLL_INTERVAL);
        SetColors(surface, device, Rgb(0, 0, 1));
        nanoleaf.Receive(x => TestNanoleaf.IsAll(x, 0, 0, 255));
        Assert.AreEqual(2, nanoleaf.ExternalControlStarts);

        // The effect picked last is the one shown again
        await provider.ReleaseControlAsync();
        Assert.AreEqual("Flames", nanoleaf.Effect);
    }

    [TestMethod]
    public async Task AColorPickedInTheAppIsReplacedByTheStream()
    {
        await using TestNanoleaf nanoleaf = new();
        FakeTimeProvider time = new();
        (NanoleafDeviceProvider _, RGBSurface surface, IRGBDevice _) = await StartAsync(nanoleaf, time);

        nanoleaf.PickColor(120, 80);
        await WaitUntilAsync(() => nanoleaf.IsStreaming, time, POLL_INTERVAL);

        await surface.DisposeAsync();
        Assert.AreEqual(new TestRequest("PUT", $"{API}/state", """{"hue":{"value":120},"sat":{"value":80}}"""), nanoleaf.Requests.Last());
    }

    [TestMethod]
    public async Task ADeviceSwitchedOffInTheAppIsNotSwitchedOn()
    {
        await using TestNanoleaf nanoleaf = new();
        FakeTimeProvider time = new();
        (NanoleafDeviceProvider _, RGBSurface surface, IRGBDevice _) = await StartAsync(nanoleaf, time);
        await using RGBSurface _ = surface;

        nanoleaf.IsOn = false;
        nanoleaf.PickEffect("Flames");
        int polls = nanoleaf.GetRequests("GET", $"{API}/").Length;
        await WaitUntilAsync(() => nanoleaf.GetRequests("GET", $"{API}/").Length > (polls + 3), time, POLL_INTERVAL);
        Assert.IsFalse(nanoleaf.IsOn);

        nanoleaf.IsOn = true;
        await WaitUntilAsync(() => nanoleaf.IsStreaming, time, POLL_INTERVAL);
    }

    [TestMethod]
    public async Task AnAnswerOlderThanTheStartDoesNotRestartTheExternalControl()
    {
        TaskCompletionSource start = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using TestNanoleaf nanoleaf = new() { ExternalControlDelay = start.Task };
        FakeTimeProvider time = new();
        await using NanoleafDeviceProvider provider = new(Options(time, nanoleaf));
        await provider.StartAsync();
        await WaitUntilAsync(() => nanoleaf.ExternalControlStarts == 1);

        // The device answers the poll while the start is running, the answer comes after it
        await Task.Delay(100);
        TaskCompletionSource answer = nanoleaf.HoldInfo();
        time.Advance(POLL_INTERVAL);
        await WaitUntilAsync(() => nanoleaf.IsInfoHeld);

        start.SetResult();
        await WaitUntilAsync(() => nanoleaf.IsStreaming);
        await Task.Delay(100);
        answer.SetResult();

        int polls = nanoleaf.GetRequests("GET", $"{API}/").Length;
        await WaitUntilAsync(() => nanoleaf.GetRequests("GET", $"{API}/").Length > (polls + 1), time, POLL_INTERVAL);
        Assert.AreEqual(1, nanoleaf.ExternalControlStarts);
    }

    [TestMethod]
    public async Task TheEffectIsShownAgainAfterAMissedPoll()
    {
        await using TestNanoleaf nanoleaf = new();
        FakeTimeProvider time = new();
        (NanoleafDeviceProvider _, RGBSurface surface, IRGBDevice _) = await StartAsync(nanoleaf, time);

        await Task.Delay(100);
        nanoleaf.InfoFailures = 1;
        time.Advance(POLL_INTERVAL);
        await WaitUntilAsync(() => nanoleaf.InfoFailures == 0);
        await Task.Delay(100);

        await surface.DisposeAsync();
        Assert.AreEqual("Northern Lights", nanoleaf.Effect);
    }

    [TestMethod]
    public async Task AnInfoLargerThanDevicesSendIsNotRead()
    {
        await using TestNanoleaf nanoleaf = new() { Name = new string('x', 1024 * 1024) };
        TestLogger logger = new();
        await using NanoleafDeviceProvider provider = new(Options(new FakeTimeProvider(), nanoleaf), logger);

        Assert.IsEmpty((await provider.StartAsync()).Devices);
        Assert.AreEqual(1, logger.Count(18000));
    }

    [TestMethod]
    public async Task AMovedPanelReplacesTheDevice()
    {
        await using TestNanoleaf nanoleaf = new();
        FakeTimeProvider time = new();
        await using NanoleafDeviceProvider provider = new(Options(time, nanoleaf));
        IRGBDevice device = (await provider.StartAsync()).Devices.Single();

        // Placed below the second one in the app
        nanoleaf.ChangePanels(x => x[2] = x[2] with { X = 150, Y = -50 });
        await WaitUntilAsync(() => provider.Devices is [{ } replaced] && (replaced != device), time, POLL_INTERVAL);

        IRGBDevice replacement = provider.Devices.Single();
        Assert.AreEqual(device.Id, replacement.Id);
        Assert.AreEqual(new Point(100, 100), replacement.Leds[LedId.Custom3]!.Location);
    }

    [TestMethod]
    public async Task TheColorsAreSentAtMostEvery100Milliseconds()
    {
        await using TestNanoleaf nanoleaf = new();
        FakeTimeProvider time = new();
        NanoleafDeviceProviderOptions options = Options(time, nanoleaf);
        options.MinUpdateInterval = null;
        await using NanoleafDeviceProvider provider = new(options);
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);
        IRGBDevice device = provider.Devices.Single();

        bool isRed = false;
        SetColors(surface, device, Rgb(1, 0, 0));
        await WaitUntilAsync(() => isRed |= nanoleaf.ReceiveAvailable().Any(x => TestNanoleaf.IsAll(x, 255, 0, 0)), time, HEARTBEAT_INTERVAL);

        // Moved on by whole heartbeats, the last write is at the current time once it is sent
        await Task.Delay(100);
        nanoleaf.ReceiveAvailable();

        SetColors(surface, device, Rgb(0, 0, 1));
        await Task.Delay(200);
        Assert.IsFalse(nanoleaf.ReceiveAvailable().Any(x => TestNanoleaf.IsAll(x, 0, 0, 255)));

        time.Advance(TimeSpan.FromMilliseconds(100));
        nanoleaf.Receive(x => TestNanoleaf.IsAll(x, 0, 0, 255));
    }

    [TestMethod]
    public async Task AHeartbeatRepeatsTheColors()
    {
        await using TestNanoleaf nanoleaf = new();
        FakeTimeProvider time = new();
        (NanoleafDeviceProvider _, RGBSurface surface, IRGBDevice device) = await StartAsync(nanoleaf, time);
        await using RGBSurface _ = surface;

        SetColors(surface, device, Rgb(0, 0, 1));
        byte[] frame = nanoleaf.Receive(x => TestNanoleaf.IsAll(x, 0, 0, 255));

        nanoleaf.ReceiveAvailable();
        byte[] heartbeat = null;
        await WaitUntilAsync(() => (heartbeat = nanoleaf.ReceiveAvailable().FirstOrDefault()) != null, time, HEARTBEAT_INTERVAL);

        CollectionAssert.AreEqual(frame, heartbeat);
    }

    [TestMethod]
    public async Task APairingDeviceGivesAToken()
    {
        await using TestNanoleaf nanoleaf = new();

        NanoleafPairingException exception = await Assert.ThrowsExactlyAsync<NanoleafPairingException>(() => NanoleafAuthorization.RequestTokenAsync(nanoleaf.Address));
        Assert.AreEqual(nanoleaf.Address, exception.Address);

        nanoleaf.IsPairing = true;
        Assert.AreEqual(nanoleaf.NewToken, await NanoleafAuthorization.RequestTokenAsync(nanoleaf.Address));

        await NanoleafAuthorization.DeleteTokenAsync(nanoleaf.Address, TestNanoleaf.AUTH_TOKEN);
        Assert.AreEqual(new TestRequest("DELETE", API, ""), nanoleaf.Requests.Last());

        await Assert.ThrowsExactlyAsync<ArgumentException>(() => NanoleafAuthorization.RequestTokenAsync("nanoleaf/x"));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => NanoleafAuthorization.DeleteTokenAsync(nanoleaf.Address, ""));
    }

    #endregion
}
