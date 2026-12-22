using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.PhilipsHue;

namespace RGB.NET.Devices.Tests.PhilipsHue;

[TestClass]
public class PhilipsHueDeviceProviderTest
{
    #region Constants

    private static readonly TimeSpan REQUEST_TIMEOUT = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan POLL_INTERVAL = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan HEARTBEAT_INTERVAL = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan WAIT_TIMEOUT = TimeSpan.FromSeconds(10);

    private const string CLIENT_KEY = "0123456789ABCDEF0123456789ABCDEF";

    #endregion

    #region Helper

    private static PhilipsHueDeviceProviderOptions Options(FakeTimeProvider time, params PhilipsHueBridgeDefinition[] definitions)
        => new()
           {
               BridgeDefinitions = [.. definitions],
               RequestTimeout = REQUEST_TIMEOUT,
               TimeProvider = time,
               Watch = { PollInterval = POLL_INTERVAL, Debounce = TimeSpan.Zero },
               SessionRetry = { Enabled = false },
               TrustedRoots = TestHueCertificates.Roots,
               // The fake time does not move on by itself, the interval of the provider is tested on its own
               MinUpdateInterval = TimeSpan.Zero
           };

    private static PhilipsHueBridgeDefinition Definition(TestPhilipsHue bridge, string configuration = null) => new(bridge.Address, bridge.ApplicationKey, bridge.ClientKey, configuration);

    private static PhilipsHueDeviceProviderOptions Options(FakeTimeProvider time, params TestPhilipsHue[] bridges)
        => Options(time, [.. bridges.Select(x => Definition(x))]);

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

    private static async Task<(PhilipsHueDeviceProvider Provider, RGBSurface Surface, IRGBDevice Device)> StartAsync(TestPhilipsHue bridge, FakeTimeProvider time = null, TestLogger logger = null)
    {
        time ??= new FakeTimeProvider();
        PhilipsHueDeviceProvider provider = new(Options(time, bridge), logger);
        RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider, x => x.OwnsProvider = true);

        // The colors are sent once the session is open, the heartbeat repeats them if the first message on the new flow got lost
        IRGBDevice device = provider.Devices.Single();
        SetColors(surface, device, Rgb(1, 0, 0));

        bool isRed = false;
        await WaitUntilAsync(() => isRed |= bridge.ReceiveAvailable().Any(x => TestPhilipsHue.IsAll(x, ushort.MaxValue, 0, 0)), time, HEARTBEAT_INTERVAL);

        return (provider, surface, device);
    }

    #endregion

    #region Tests

    [TestMethod]
    public void TheOptionsAreValidated()
    {
        // Invalid bridges are skipped instead of failing the provider
        static void AssertSkipped(PhilipsHueBridgeDefinition definition, string property)
        {
            PhilipsHueDeviceProviderOptions options = new() { BridgeDefinitions = [new("hue.local", "key", CLIENT_KEY), definition] };

            OptionsProblem problem = options.GetProblems().Single();
            Assert.AreSame(definition, problem.Definition, problem.Message);
            Assert.AreEqual(property, problem.Property, problem.Message);

            using PhilipsHueDeviceProvider provider = new(options);
        }

        Assert.ThrowsExactly<ArgumentException>(() => new PhilipsHueDeviceProvider(new PhilipsHueDeviceProviderOptions { BridgeDefinitions = null! }));
        Assert.ThrowsExactly<ArgumentException>(() => new PhilipsHueDeviceProvider(new PhilipsHueDeviceProviderOptions { BridgeDefinitions = [null!] }));
        Assert.ThrowsExactly<ArgumentException>(() => new PhilipsHueDeviceProvider(new PhilipsHueDeviceProviderOptions { RequestTimeout = TimeSpan.Zero }));

        foreach (string address in new[] { "", " ", "https://hue", "hue/x", "hue?x", "user@hue", "hue:port", "hue:0", "[fe80::1]", "[fe80::1]:443" })
            AssertSkipped(new PhilipsHueBridgeDefinition(address, "key", CLIENT_KEY), nameof(PhilipsHueBridgeDefinition.Address));

        foreach (string key in new[] { null, "", " " })
            AssertSkipped(new PhilipsHueBridgeDefinition("hue.local", key, CLIENT_KEY), nameof(PhilipsHueBridgeDefinition.ApplicationKey));

        foreach (string clientKey in new[] { null, "", " ", "0", "0123456789ABCDEF0123456789ABCDEG" })
            AssertSkipped(new PhilipsHueBridgeDefinition("hue.local", "key", clientKey), nameof(PhilipsHueBridgeDefinition.ClientKey));

        AssertSkipped(new PhilipsHueBridgeDefinition("hue.local", "key", CLIENT_KEY, " "), nameof(PhilipsHueBridgeDefinition.EntertainmentConfiguration));

        using PhilipsHueDeviceProvider provider = new(new PhilipsHueDeviceProviderOptions { BridgeDefinitions = [new("hue.local", "key", CLIENT_KEY), new("192.168.0.42:8443", "key", CLIENT_KEY.ToLowerInvariant(), "TV area")] });
        Assert.AreEqual("PhilipsHue", provider.Name);
        Assert.IsTrue(provider.SupportsControlHandoff);
    }

    [TestMethod]
    public void AddressesDefaultToHttps()
    {
        Assert.IsTrue(PhilipsHueAPI.TryGetBaseAddress("hue.local", out Uri baseAddress));
        Assert.AreEqual("https://hue.local/", baseAddress.AbsoluteUri);

        Assert.IsTrue(PhilipsHueAPI.TryGetBaseAddress("192.168.0.42:8443", out baseAddress));
        Assert.AreEqual("https://192.168.0.42:8443/", baseAddress.AbsoluteUri);
    }

    [TestMethod]
    public void TheRootsAreThoseOfTheBridges()
    {
        X509Certificate2Collection roots = PhilipsHueCertificates.GetRoots();

        // The fingerprints openHAB and the bridges publish
        CollectionAssert.AreEqual(new[] { "F0BD8E6509E82F774D63BC009D5388C969FE3DCF7D6D541D6351B72B898D8ACF", "D8B89448B2AF8E1676185AC07219EE9DCBC8F01C122A026A2A4B7B5CFE0328B8" },
                                  roots.Select(x => x.GetCertHashString(HashAlgorithmName.SHA256)).ToArray());
        CollectionAssert.AreEqual(new[] { "root-bridge", "Hue Root CA 01" }, roots.Select(x => x.GetNameInfo(X509NameType.SimpleName, false)).ToArray());
    }

    [TestMethod]
    public void TheFrameHasTheLayoutOfHueStream()
    {
        PhilipsHueFrame frame = new(TestPhilipsHue.CONFIGURATION_ID, [0, 7]);
        frame.SetColor(0, Rgb(1, 0.5f, 0));
        frame.SetColor(1, Rgb(0, 0, 1));

        byte[] message = frame.Messages[0];
        string expected = "4875655374726561" + "6D" // "HueStream"
                        + "0200" // version 2.0
                        + "00" // sequence
                        + "0000" // reserved
                        + "00" // RGB
                        + "00" // reserved
                        + Convert.ToHexString("1a8d99cc-967b-44f2-9202-43f976c0fa6b"u8)
                        + "00" + "FFFF" + "8000" + "0000" // channel 0
                        + "07" + "0000" + "0000" + "FFFF"; // channel 7
        Assert.AreEqual(expected, Convert.ToHexString(message));
    }

    [TestMethod]
    public void MoreThan20ChannelsAreSplit()
    {
        PhilipsHueFrame frame = new(TestPhilipsHue.CONFIGURATION_ID, [.. Enumerable.Range(0, 25).Select(x => (byte)x)]);
        frame.SetColor(24, Rgb(0, 1, 0));

        Assert.AreEqual(2, frame.Messages.Length);
        Assert.HasCount(20, TestPhilipsHue.ChannelsOf(frame.Messages[0]));
        CollectionAssert.AreEqual(new[] { 20, 21, 22, 23, 24 }, TestPhilipsHue.ChannelsOf(frame.Messages[1]).Select(x => x.Id).ToArray());
        Assert.AreEqual((24, (ushort)0, ushort.MaxValue, (ushort)0), TestPhilipsHue.ChannelsOf(frame.Messages[1])[4]);
        Assert.AreEqual(TestPhilipsHue.CONFIGURATION_ID, TestPhilipsHue.ConfigurationIdOf(frame.Messages[1]));
    }

    [TestMethod]
    public async Task TheDeviceIsLoadedFromTheConfiguration()
    {
        await using TestPhilipsHue bridge = new();
        await using PhilipsHueDeviceProvider provider = new(Options(new FakeTimeProvider(), bridge));

        IRGBDevice device = (await provider.StartAsync()).Devices.Single();
        PhilipsHueRGBDeviceInfo info = (PhilipsHueRGBDeviceInfo)device.DeviceInfo;

        Assert.AreEqual(new DeviceId("PhilipsHue", $"bridge:{TestPhilipsHue.BRIDGE_ID}:{TestPhilipsHue.CONFIGURATION_ID}"), device.Id);
        Assert.AreEqual(RGBDeviceType.Unknown, info.DeviceType);
        Assert.AreEqual("Philips Hue", info.Manufacturer);
        Assert.AreEqual("TV area", info.Model);
        Assert.AreEqual("Philips Hue TV area", info.DeviceName);
        Assert.AreEqual(bridge.Address, info.Address);
        Assert.AreEqual(TestPhilipsHue.BRIDGE_ID, info.BridgeId);
        Assert.AreEqual(TestPhilipsHue.CONFIGURATION_ID, info.EntertainmentConfigurationId);

        // Seen from above with the screen at the top: left and right of the screen, behind the couch in the middle
        CollectionAssert.AreEqual(new[] { LedId.Custom1, LedId.Custom2, LedId.Custom3 }, device.Leds.Select(x => x.Id).ToArray());
        CollectionAssert.AreEqual(new[] { new Point(0, 0), new Point(200, 0), new Point(100, 200) }, device.Leds.Select(x => x.Location).ToArray());
        Assert.IsTrue(device.Leds.All(x => (x.Size == new Size(20)) && (x.Shape == Shape.Circle)));
    }

    [TestMethod]
    public async Task TheLedsAreTheChannelIds()
    {
        await using TestPhilipsHue bridge = new();
        bridge.Configuration.Channels.Clear();
        bridge.Configuration.Channels.AddRange([new TestChannel(5, 0.5f, 0), new TestChannel(2, 2, -3), new TestChannel(5, 0, 0), new TestChannel(300, 0, 0)]);
        (PhilipsHueDeviceProvider _, RGBSurface surface, IRGBDevice device) = await StartAsync(bridge);
        await using RGBSurface _ = surface;

        // Ordered by id, a duplicate and an id the stream cannot address are skipped, positions outside the area are clamped
        CollectionAssert.AreEqual(new[] { LedId.Custom3, LedId.Custom6 }, device.Leds.Select(x => x.Id).ToArray());
        CollectionAssert.AreEqual(new[] { new Point(200, 200), new Point(150, 100) }, device.Leds.Select(x => x.Location).ToArray());

        SetColors(surface, device, Rgb(1, 0, 0), 1, Rgb(0, 0, 1));
        byte[] message = bridge.Receive(x => TestPhilipsHue.ChannelsOf(x)[1].B == ushort.MaxValue);
        CollectionAssert.AreEqual(new[] { (2, ushort.MaxValue, (ushort)0, (ushort)0), (5, (ushort)0, (ushort)0, ushort.MaxValue) }, TestPhilipsHue.ChannelsOf(message));
    }

    [TestMethod]
    public async Task TheDefinitionOverridesTheNames()
    {
        await using TestPhilipsHue bridge = new();
        await using PhilipsHueDeviceProvider provider = new(Options(new FakeTimeProvider(), new PhilipsHueBridgeDefinition(bridge.Address, bridge.ApplicationKey, bridge.ClientKey, null, "Maker", "Room")));

        IRGBDeviceInfo info = (await provider.StartAsync()).Devices.Single().DeviceInfo;

        Assert.AreEqual(("Maker", "Room"), (info.Manufacturer, info.Model));
    }

    [TestMethod]
    public async Task TheOptionsAreCopied()
    {
        await using TestPhilipsHue bridge = new();
        PhilipsHueDeviceProviderOptions options = Options(new FakeTimeProvider(), bridge);
        await using PhilipsHueDeviceProvider provider = new(options);

        options.BridgeDefinitions.Clear();

        Assert.HasCount(1, (await provider.StartAsync()).Devices);
    }

    [TestMethod]
    public async Task TheConfigurationIsSelectedByIdOrName()
    {
        await using TestPhilipsHue bridge = new();
        bridge.Configurations.Add(new TestEntertainmentConfiguration(TestPhilipsHue.OTHER_CONFIGURATION_ID, "Desk", new TestChannel(0, 0, 0)));

        foreach (string selection in new[] { TestPhilipsHue.OTHER_CONFIGURATION_ID, TestPhilipsHue.OTHER_CONFIGURATION_ID.ToUpperInvariant(), "desk", " Desk " })
        {
            await using PhilipsHueDeviceProvider provider = new(Options(new FakeTimeProvider(), Definition(bridge, selection)));
            PhilipsHueRGBDeviceInfo info = (PhilipsHueRGBDeviceInfo)(await provider.StartAsync()).Devices.Single().DeviceInfo;

            Assert.AreEqual((TestPhilipsHue.OTHER_CONFIGURATION_ID, "Desk"), (info.EntertainmentConfigurationId, info.Model), selection);
        }

        // Without a selection the first by name is used, the id decides between equal names
        bridge.Configurations.Add(new TestEntertainmentConfiguration("0c2d4f6a-8b1c-4e3d-a5f7-9e0b2c4d6f8a", "desk", new TestChannel(0, 0, 0)));
        {
            TestLogger logger = new();
            await using PhilipsHueDeviceProvider provider = new(Options(new FakeTimeProvider(), Definition(bridge, null)), logger);
            PhilipsHueRGBDeviceInfo info = (PhilipsHueRGBDeviceInfo)(await provider.StartAsync()).Devices.Single().DeviceInfo;

            Assert.AreEqual("0c2d4f6a-8b1c-4e3d-a5f7-9e0b2c4d6f8a", info.EntertainmentConfigurationId);
            Assert.AreEqual(1, logger.Count(20006));
        }

        // An unknown or an ambiguous one loads nothing
        foreach (string selection in new[] { "Kitchen", "Desk" })
        {
            TestLogger logger = new();
            await using PhilipsHueDeviceProvider provider = new(Options(new FakeTimeProvider(), Definition(bridge, selection)), logger);

            Assert.IsEmpty((await provider.StartAsync()).Devices, selection);
            Assert.AreEqual(1, logger.Count(20000), selection);
        }
    }

    [TestMethod]
    public async Task BridgesWithAnUntrustedCertificateAreSkipped()
    {
        // The certificate names the bridge id and not the address, that alone is accepted
        await using TestPhilipsHue untrusted = new(isTrusted: false);
        TestLogger logger = new();
        await using PhilipsHueDeviceProvider provider = new(Options(new FakeTimeProvider(), untrusted), logger);

        Assert.IsEmpty((await provider.StartAsync()).Devices);
        Assert.AreEqual(1, logger.Count(20000));
        Assert.IsEmpty(untrusted.Requests);

        // The default roots are only those of the bridges
        await using TestPhilipsHue bridge = new();
        PhilipsHueDeviceProviderOptions options = Options(new FakeTimeProvider(), bridge);
        options.TrustedRoots = null;
        await using PhilipsHueDeviceProvider strict = new(options);

        Assert.IsEmpty((await strict.StartAsync()).Devices);
    }

    [TestMethod]
    public async Task BridgesThatDoNotAcceptTheKeyAreSkipped()
    {
        await using TestPhilipsHue bridge = new();
        FakeTimeProvider time = new();
        TestLogger logger = new();
        await using PhilipsHueDeviceProvider provider = new(Options(time, new PhilipsHueBridgeDefinition(bridge.Address, "wrong", bridge.ClientKey)), logger);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        Assert.IsEmpty(result.Devices);
        Assert.AreEqual(1, logger.Count(20000));

        // Only the first failure is logged
        int requests = bridge.Requests.Count;
        await WaitUntilAsync(() => bridge.Requests.Count > (requests + 2), time, POLL_INTERVAL);
        Assert.AreEqual(1, logger.Count(20000));
        Assert.AreEqual(HttpStatusCode.Forbidden, ((HttpRequestException)logger.Entries.First(x => x.EventId == 20000).Exception).StatusCode);
    }

    [TestMethod]
    public async Task ABridgeConfiguredTwiceIsLoadedOnce()
    {
        await using TestPhilipsHue bridge = new();
        bridge.Configurations.Add(new TestEntertainmentConfiguration(TestPhilipsHue.OTHER_CONFIGURATION_ID, "Desk", new TestChannel(0, 0, 0)));
        TestLogger logger = new();

        // A bridge streams to one configuration at a time
        await using PhilipsHueDeviceProvider provider = new(Options(new FakeTimeProvider(), Definition(bridge, "TV area"), Definition(bridge, "Desk")), logger);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual("TV area", result.Devices.Single().DeviceInfo.Model);
        Assert.AreEqual(1, logger.Count(20001));
    }

    [TestMethod]
    public async Task TheStreamingIsStartedBeforeTheColorsAreSent()
    {
        await using TestPhilipsHue bridge = new();
        (PhilipsHueDeviceProvider _, RGBSurface surface, IRGBDevice device) = await StartAsync(bridge);
        await using RGBSurface _ = surface;

        TestHueRequest[] puts = [.. bridge.Requests.Where(x => x.Method == "PUT")];
        Assert.HasCount(1, puts);
        Assert.AreEqual(new TestHueRequest("PUT", $"/clip/v2/resource/entertainment_configuration/{TestPhilipsHue.CONFIGURATION_ID}", """{"action":"start"}"""), puts[0]);
        Assert.AreEqual(1, bridge.OpenSessions);

        SetColors(surface, device, Rgb(0, 0, 1), 1, Rgb(64 / 255f, 128 / 255f, 1));
        byte[] message = bridge.Receive(x => TestPhilipsHue.ChannelsOf(x)[1].R != 0);

        Assert.AreEqual(TestPhilipsHue.CONFIGURATION_ID, TestPhilipsHue.ConfigurationIdOf(message));
        CollectionAssert.AreEqual(new[] { (0, (ushort)0, (ushort)0, ushort.MaxValue), (1, (ushort)(64 * 257), (ushort)(128 * 257), ushort.MaxValue), (2, (ushort)0, (ushort)0, ushort.MaxValue) },
                                  TestPhilipsHue.ChannelsOf(message));
    }

    [TestMethod]
    public async Task ChangesSmallerThan8BitAreSent()
    {
        await using TestPhilipsHue bridge = new();
        (PhilipsHueDeviceProvider _, RGBSurface surface, IRGBDevice device) = await StartAsync(bridge);
        await using RGBSurface _ = surface;

        SetColors(surface, device, Rgb(0, 0, 32768f / ushort.MaxValue));
        bridge.Receive(x => TestPhilipsHue.IsAll(x, 0, 0, 32768));

        SetColors(surface, device, Rgb(0, 0, 32778f / ushort.MaxValue));
        bridge.Receive(x => TestPhilipsHue.IsAll(x, 0, 0, 32778));
    }

    [TestMethod]
    public async Task ABridgeWithoutApplicationIdsGetsTheApplicationKey()
    {
        await using TestPhilipsHue bridge = new() { ApplicationId = null };
        (PhilipsHueDeviceProvider _, RGBSurface surface, IRGBDevice _) = await StartAsync(bridge);

        Assert.AreEqual(1, bridge.OpenSessions);
        await surface.DisposeAsync();
    }

    [TestMethod]
    public async Task WhileAnotherApplicationStreamsTheProviderWaits()
    {
        await using TestPhilipsHue bridge = new();
        bridge.SetStreamedByOtherApplication(true);
        FakeTimeProvider time = new();
        TestLogger logger = new();
        await using PhilipsHueDeviceProvider provider = new(Options(time, bridge), logger);
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);
        IRGBDevice device = provider.Devices.Single();

        await WaitUntilAsync(() => logger.Count(20003) == 1);
        int requests = bridge.Requests.Count;
        await WaitUntilAsync(() => bridge.Requests.Count > (requests + 4), time, POLL_INTERVAL);

        // Taking over would end the streaming of the other application
        Assert.IsEmpty(bridge.GetActions("start"));
        Assert.AreEqual(1, logger.Count(20003));

        bridge.SetStreamedByOtherApplication(false);
        await WaitUntilAsync(() => bridge.OpenSessions == 1, time, POLL_INTERVAL);

        SetColors(surface, device, Rgb(1, 0, 0));
        bridge.Receive(x => TestPhilipsHue.IsAll(x, ushort.MaxValue, 0, 0));
    }

    [TestMethod]
    public async Task AStreamTheBridgeEndedIsStartedAgain()
    {
        await using TestPhilipsHue bridge = new();
        FakeTimeProvider time = new();
        TestLogger logger = new();
        (PhilipsHueDeviceProvider _, RGBSurface surface, IRGBDevice device) = await StartAsync(bridge, time, logger);
        await using RGBSurface _ = surface;

        // Like after a few seconds without colors
        bridge.EndStream();
        await WaitUntilAsync(() => bridge.GetActions("start").Length == 2, time, POLL_INTERVAL);
        await WaitUntilAsync(() => bridge.OpenSessions == 1);

        SetColors(surface, device, Rgb(0, 1, 0));
        bridge.Receive(x => TestPhilipsHue.IsAll(x, 0, ushort.MaxValue, 0));
        Assert.AreEqual(1, logger.Count(20004));

        // The streaming that was left is stopped first, so the bridge takes the new session
        TestHueRequest[] puts = [.. bridge.Requests.Where(x => x.Method == "PUT")];
        CollectionAssert.AreEqual(new[] { "start", "stop", "start" }, puts.Select(x => System.Text.Json.JsonDocument.Parse(x.Body).RootElement.GetProperty("action").GetString()).ToArray());
    }

    [TestMethod]
    public async Task TheStreamingIsStoppedWhileTheControlIsReleased()
    {
        await using TestPhilipsHue bridge = new();
        (PhilipsHueDeviceProvider provider, RGBSurface surface, IRGBDevice device) = await StartAsync(bridge);
        await using RGBSurface _ = surface;

        await provider.ReleaseControlAsync();

        Assert.AreEqual(DeviceConnectionState.Suspended, device.ConnectionState);
        Assert.HasCount(1, bridge.GetActions("stop"));
        Assert.IsFalse(bridge.Configuration.IsActive);
        await WaitUntilAsync(() => (bridge.OpenSessions == 0) && (bridge.CloseNotifies == 1));

        await provider.ResumeControlAsync();

        Assert.AreEqual(DeviceConnectionState.Connected, device.ConnectionState);
        Assert.HasCount(2, bridge.GetActions("start"));
        await WaitUntilAsync(() => bridge.OpenSessions == 1);
        SetColors(surface, device, Rgb(0, 0, 1));
        bridge.Receive(x => TestPhilipsHue.IsAll(x, 0, 0, ushort.MaxValue));
    }

    [TestMethod]
    public async Task TheStreamingIsStoppedWhenTheProviderStops()
    {
        await using TestPhilipsHue bridge = new();
        (PhilipsHueDeviceProvider _, RGBSurface surface, IRGBDevice _) = await StartAsync(bridge);

        await surface.DisposeAsync();

        Assert.HasCount(1, bridge.GetActions("stop"));
        Assert.IsFalse(bridge.Configuration.IsActive);
        await WaitUntilAsync(() => (bridge.OpenSessions == 0) && (bridge.CloseNotifies == 1));
    }

    [TestMethod]
    public async Task AFailedStartIsTriedAgainWithThePoll()
    {
        await using TestPhilipsHue bridge = new() { StartFailures = 1 };
        FakeTimeProvider time = new();
        TestLogger logger = new();
        await using PhilipsHueDeviceProvider provider = new(Options(time, bridge), logger);
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);
        IRGBDevice device = provider.Devices.Single();

        await WaitUntilAsync(() => logger.Count(20002) == 1);
        Assert.AreEqual(0, bridge.OpenSessions);

        await WaitUntilAsync(() => bridge.OpenSessions == 1, time, POLL_INTERVAL);
        SetColors(surface, device, Rgb(1, 0, 0));
        bridge.Receive(x => TestPhilipsHue.IsAll(x, ushort.MaxValue, 0, 0));

        Assert.AreEqual(1, logger.Count(20002));
        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, ((HttpRequestException)logger.Entries.First(x => x.EventId == 20002).Exception).StatusCode);
    }

    [TestMethod]
    public async Task WithoutWatchingAFailedStartIsTriedAgainAfterADelay()
    {
        await using TestPhilipsHue bridge = new() { StartFailures = 1 };
        bridge.SetStreamedByOtherApplication(true);
        FakeTimeProvider time = new();
        TestLogger logger = new();
        PhilipsHueDeviceProviderOptions options = Options(time, bridge);
        options.Watch.Enabled = false;
        await using PhilipsHueDeviceProvider provider = new(options, logger);
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);

        // Waiting for the other application is no failure, but it is checked again, too
        await WaitUntilAsync(() => logger.Count(20003) == 1);
        bridge.SetStreamedByOtherApplication(false);
        await WaitUntilAsync(() => bridge.OpenSessions == 1, time, TimeSpan.FromSeconds(1));

        Assert.AreEqual(1, logger.Count(20002));
        Assert.HasCount(2, bridge.GetActions("start"));
    }

    [TestMethod]
    public async Task AMovedChannelReplacesTheDevice()
    {
        await using TestPhilipsHue bridge = new();
        FakeTimeProvider time = new();
        await using PhilipsHueDeviceProvider provider = new(Options(time, bridge));
        IRGBDevice device = (await provider.StartAsync()).Devices.Single();

        // Moved from behind the couch to the middle of the room
        bridge.Change(x => x.Configuration.Channels[2] = x.Configuration.Channels[2] with { Y = 0 });
        await WaitUntilAsync(() => provider.Devices is [{ } replaced] && (replaced != device), time, POLL_INTERVAL);

        IRGBDevice replacement = provider.Devices.Single();
        Assert.AreEqual(device.Id, replacement.Id);
        Assert.AreEqual(new Point(100, 100), replacement.Leds[LedId.Custom3]!.Location);
    }

    [TestMethod]
    public async Task TheColorsAreSentAtMostEvery20Milliseconds()
    {
        await using TestPhilipsHue bridge = new();
        FakeTimeProvider time = new();
        PhilipsHueDeviceProviderOptions options = Options(time, bridge);
        options.MinUpdateInterval = null;
        await using PhilipsHueDeviceProvider provider = new(options);
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);
        IRGBDevice device = provider.Devices.Single();

        bool isRed = false;
        SetColors(surface, device, Rgb(1, 0, 0));
        await WaitUntilAsync(() => isRed |= bridge.ReceiveAvailable().Any(x => TestPhilipsHue.IsAll(x, ushort.MaxValue, 0, 0)), time, HEARTBEAT_INTERVAL);

        // Moved on by whole heartbeats, the last write is at the current time once it is sent
        await Task.Delay(100);
        bridge.ReceiveAvailable();

        SetColors(surface, device, Rgb(0, 0, 1));
        await Task.Delay(200);
        Assert.IsFalse(bridge.ReceiveAvailable().Any(x => TestPhilipsHue.IsAll(x, 0, 0, ushort.MaxValue)));

        time.Advance(TimeSpan.FromMilliseconds(20));
        bridge.Receive(x => TestPhilipsHue.IsAll(x, 0, 0, ushort.MaxValue));
    }

    [TestMethod]
    public async Task AHeartbeatRepeatsTheColors()
    {
        await using TestPhilipsHue bridge = new();
        FakeTimeProvider time = new();
        (PhilipsHueDeviceProvider _, RGBSurface surface, IRGBDevice device) = await StartAsync(bridge, time);
        await using RGBSurface _ = surface;

        SetColors(surface, device, Rgb(0, 0, 1));
        byte[] message = bridge.Receive(x => TestPhilipsHue.IsAll(x, 0, 0, ushort.MaxValue));

        bridge.ReceiveAvailable();
        byte[] heartbeat = null;
        await WaitUntilAsync(() => (heartbeat = bridge.ReceiveAvailable().FirstOrDefault()) != null, time, HEARTBEAT_INTERVAL);

        // Only the sequence differs
        CollectionAssert.AreEqual(TestPhilipsHue.ChannelsOf(message), TestPhilipsHue.ChannelsOf(heartbeat));
        Assert.AreNotEqual(message[PhilipsHueFrame.SEQUENCE_OFFSET], heartbeat[PhilipsHueFrame.SEQUENCE_OFFSET]);
    }

    [TestMethod]
    public async Task ARegistrationNeedsThePressedLinkButton()
    {
        await using TestPhilipsHue bridge = new();

        PhilipsHueLinkButtonException exception = await Assert.ThrowsExactlyAsync<PhilipsHueLinkButtonException>(() => PhilipsHueBridge.RegisterWithRootsAsync(bridge.Address, "RGB.NET", "Desktop", TestHueCertificates.Roots, default));
        Assert.AreEqual(bridge.Address, exception.Address);

        bridge.IsLinkButtonPressed = true;
        PhilipsHueCredentials credentials = await PhilipsHueBridge.RegisterWithRootsAsync(bridge.Address, "RGB.NET", "Desktop", TestHueCertificates.Roots, default);

        Assert.AreEqual(new PhilipsHueCredentials(bridge.ApplicationKey, bridge.ClientKey), credentials);

        // The keys do not end up in logs
        Assert.AreEqual("PhilipsHueCredentials { ApplicationKey = ***, ClientKey = *** }", credentials.ToString());
        Assert.AreEqual(new TestHueRequest("POST", "/api", """{"devicetype":"RGB.NET#Desktop","generateclientkey":true}"""), bridge.Requests.Last());

        foreach ((string application, string device) in new[] { ("", "Desktop"), ("RGB.NET", " "), ("RGB#NET", "Desktop"), (new string('a', 21), "Desktop"), ("RGB.NET", new string('a', 20)) })
            await Assert.ThrowsExactlyAsync<ArgumentException>(() => PhilipsHueBridge.RegisterAsync(bridge.Address, application, device));

        await Assert.ThrowsExactlyAsync<ArgumentException>(() => PhilipsHueBridge.RegisterAsync("hue/x", "RGB.NET", "Desktop"));

        // The certificate of the fake is not signed by the roots of the bridges
        await Assert.ThrowsExactlyAsync<HttpRequestException>(() => PhilipsHueBridge.RegisterAsync(bridge.Address, "RGB.NET", "Desktop"));
    }

    [TestMethod]
    public async Task TheConfigurationsCanBeListed()
    {
        await using TestPhilipsHue bridge = new();
        bridge.Configurations.Add(new TestEntertainmentConfiguration(TestPhilipsHue.OTHER_CONFIGURATION_ID, "Desk", new TestChannel(0, 0, 0)));

        IReadOnlyList<PhilipsHueEntertainmentConfiguration> configurations = await PhilipsHueBridge.GetEntertainmentConfigurationsWithRootsAsync(bridge.Address, bridge.ApplicationKey, TestHueCertificates.Roots, default);

        CollectionAssert.AreEqual(new[] { new PhilipsHueEntertainmentConfiguration(TestPhilipsHue.CONFIGURATION_ID, "TV area", 3), new PhilipsHueEntertainmentConfiguration(TestPhilipsHue.OTHER_CONFIGURATION_ID, "Desk", 1) },
                                  configurations.ToArray());

        await Assert.ThrowsExactlyAsync<HttpRequestException>(() => PhilipsHueBridge.GetEntertainmentConfigurationsWithRootsAsync(bridge.Address, "wrong", TestHueCertificates.Roots, default));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => PhilipsHueBridge.GetEntertainmentConfigurationsAsync(bridge.Address, " "));
    }

    #endregion
}
