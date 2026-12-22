using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.DynamicLighting;

namespace RGB.NET.Devices.Tests.DynamicLighting;

[TestClass]
[OSCondition(OperatingSystems.Windows)]
public class DynamicLightingDeviceProviderTest
{
    #region Constants

    private static readonly TimeSpan WAIT_TIMEOUT = TimeSpan.FromSeconds(5);

    private static readonly string CLIENT = new DynamicLightingDeviceProviderOptions().ClientName;

    #endregion

    #region Helper

    private static TestLampArray Keyboard(string id = "KB")
        => new(id, "Test Keyboard", "keyboard", [new TestLamp(10, 10, 0x04), new TestLamp(30, 10, 0x05), new TestLamp(50, 10)]);

    private static TestLampArray Case() => new("CASE", "Test Case", "chassis", [new TestLamp(10, 10), new TestLamp(10, 30)], 20);

    private static DynamicLightingDeviceProviderOptions Options(TestDynamicLightingProxy proxy)
        => new()
           {
               PipeName = proxy.PipeName,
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

    private static void SetColors(RGBSurface surface, IRGBDevice device, params Color[] colors)
    {
        device.Submit(colors);
        surface.Update();
    }

    private static bool IsRequest(string line, string type, int handle)
        => JsonNode.Parse(line) is JsonObject message && ((string)message["type"] == type) && ((int)message["device"] == handle);

    #endregion

    #region Tests

    [TestMethod]
    public void TheOptionsAreValidated()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new DynamicLightingDeviceProvider(new DynamicLightingDeviceProviderOptions { PipeName = " " }));
        Assert.ThrowsExactly<ArgumentException>(() => new DynamicLightingDeviceProvider(new DynamicLightingDeviceProviderOptions { PipeName = "a\\b" }));
        Assert.ThrowsExactly<ArgumentException>(() => new DynamicLightingDeviceProvider(new DynamicLightingDeviceProviderOptions { ClientName = "" }));
        Assert.ThrowsExactly<ArgumentException>(() => new DynamicLightingDeviceProvider(new DynamicLightingDeviceProviderOptions { ConnectTimeout = TimeSpan.Zero }));
        Assert.ThrowsExactly<ArgumentException>(() => new DynamicLightingDeviceProvider(new DynamicLightingDeviceProviderOptions { RequestTimeout = TimeSpan.FromSeconds(-1) }));
        Assert.ThrowsExactly<ArgumentException>(() => new DynamicLightingDeviceProvider(new DynamicLightingDeviceProviderOptions { ClaimTimeout = TimeSpan.Zero }));
        Assert.ThrowsExactly<ArgumentException>(() => new DynamicLightingDeviceProvider(new DynamicLightingDeviceProviderOptions { Name = "Dynamic:Lighting" }));
    }

    [TestMethod]
    public async Task TheDevicesOfTheProxyAreLoadedAndClaimed()
    {
        await using TestDynamicLightingProxy proxy = new();
        int keyboard = await proxy.PlugAsync(Keyboard());
        int chassis = await proxy.PlugAsync(Case());
        await using DynamicLightingDeviceProvider provider = new(Options(proxy));

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        CollectionAssert.AreEquivalent(new[] { "interface:KB", "interface:CASE" }, result.Devices.Select(x => x.Id.HardwareKey).ToArray());

        IRGBDevice keyboardDevice = result.Devices.Single(x => x.DeviceInfo.DeviceType == RGBDeviceType.Keyboard);
        Assert.AreEqual("Dynamic Lighting Test Keyboard", keyboardDevice.DeviceInfo.DeviceName);
        Assert.AreEqual("keyboard", ((DynamicLightingRGBDeviceInfo)keyboardDevice.DeviceInfo).Kind);
        CollectionAssert.AreEqual(new[] { LedId.Keyboard_A, LedId.Keyboard_B, LedId.Keyboard_Custom1 }, keyboardDevice.Leds.Select(x => x.Id).ToArray());
        Assert.AreEqual(TimeSpan.FromMilliseconds(10), keyboardDevice.MinUpdateInterval);

        Assert.AreEqual(RGBDeviceType.Chassis, result.Devices.Single(x => x != keyboardDevice).DeviceInfo.DeviceType);

        JsonObject hello = JsonNode.Parse(proxy.Received.First().Line)!.AsObject();
        Assert.AreEqual("hello", (string)hello["type"]);
        Assert.AreEqual(1, (int)hello["protocol"]);
        Assert.AreEqual(CLIENT, (string)hello["client"]);
        Assert.AreEqual($"RGB.NET ({Assembly.GetEntryAssembly()!.GetName().Name})", CLIENT);

        Assert.AreEqual(CLIENT, proxy.GetOwner(keyboard));
        Assert.AreEqual(CLIENT, proxy.GetOwner(chassis));
    }

    [TestMethod]
    public async Task TheFrameIsSentAsOneLine()
    {
        await using TestDynamicLightingProxy proxy = new();
        int handle = await proxy.PlugAsync(Keyboard());
        await using DynamicLightingDeviceProvider provider = new(Options(proxy));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);

        SetColors(surface, provider.Devices.Single(), Rgb(1, 0, 0), Rgb(0, 1, 0), Rgb(0, 0, 1));
        await proxy.WaitForAsync(x => x == $"{{\"type\":\"colors\",\"device\":{handle},\"colors\":\"FF000000FF000000FF\"}}");

        // Only one lamp changes, all of them are sent
        SetColors(surface, provider.Devices.Single(), Rgb(1, 0, 0), Rgb(1, 1, 1), Rgb(0, 0, 1));
        await proxy.WaitForAsync(x => x == $"{{\"type\":\"colors\",\"device\":{handle},\"colors\":\"FF0000FFFFFF0000FF\"}}");
    }

    [TestMethod]
    public async Task ADeviceOfAnotherAppIsLoadedOnceItsFree()
    {
        await using TestDynamicLightingProxy proxy = new();
        int handle = await proxy.PlugAsync(Keyboard());
        await proxy.SetExternalOwnerAsync(handle, "Other App");
        TestLogger logger = new();
        await using DynamicLightingDeviceProvider provider = new(Options(proxy), logger);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        Assert.IsEmpty(result.Devices);
        Assert.AreEqual(1, logger.Count(14002));
        Assert.AreEqual("Other App", proxy.GetOwner(handle));

        await proxy.SetExternalOwnerAsync(handle, null);
        await WaitUntilAsync(() => provider.Devices.Length == 1);

        await WaitUntilAsync(() => proxy.GetOwner(handle) == CLIENT);
    }

    [TestMethod]
    public async Task AProxyOfAnotherProtocolIsUnavailable()
    {
        await using TestDynamicLightingProxy proxy = new() { Protocol = 2 };
        DynamicLightingDeviceProviderOptions options = Options(proxy);
        options.SessionRetry.Enabled = false;
        await using DynamicLightingDeviceProvider provider = new(options);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Unavailable, result.State);
        ProviderProblem problem = result.Problems.Single();
        Assert.AreEqual(ProviderProblemKind.ServiceUnavailable, problem.Kind);
        Assert.AreEqual("unsupportedProtocol", ((DynamicLightingProxyException)problem.Exception).Code);
    }

    [TestMethod]
    public async Task WithoutTheProxyTheProviderIsUnavailableRightAway()
    {
        DynamicLightingDeviceProviderOptions options = new() { PipeName = $"RGB.NET.Tests.Nobody.{Guid.NewGuid():N}", ConnectTimeout = TimeSpan.FromSeconds(30) };
        options.SessionRetry.Enabled = false;
        await using DynamicLightingDeviceProvider provider = new(options);

        Stopwatch watch = Stopwatch.StartNew();
        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Unavailable, result.State);
        Assert.AreEqual(ProviderProblemKind.ServiceUnavailable, result.Problems.Single().Kind);
        Assert.IsLessThan(TimeSpan.FromSeconds(5), watch.Elapsed);
    }

    [TestMethod]
    public async Task AConnectionClosedRightAfterTheWelcomeIsOpenedAgain()
    {
        await using TestDynamicLightingProxy proxy = new();
        int handle = await proxy.PlugAsync(Keyboard());
        bool isDropped = false;
        TestLogger logger = new()
                            {
                                Logged = eventId =>
                                         {
                                             // Logged before the provider uses the connection
                                             if ((eventId != 14000) || isDropped) return;

                                             isDropped = true;
                                             proxy.DropSessions();

                                             // The client reads the end of the pipe on its own thread
                                             Thread.Sleep(200);
                                         }
                            };
        await using DynamicLightingDeviceProvider provider = new(Options(proxy), logger);

        await provider.StartAsync();

        await WaitUntilAsync(() => proxy.Received.Count(x => (string)JsonNode.Parse(x.Line)!["type"] == "hello") == 2);
        await WaitUntilAsync(() => (provider.State == ProviderState.Ready) && (proxy.GetOwner(handle) == CLIENT));
    }

    [TestMethod]
    public async Task ReleasingTheControlGivesTheDevicesBack()
    {
        await using TestDynamicLightingProxy proxy = new();
        int handle = await proxy.PlugAsync(Keyboard());
        await using DynamicLightingDeviceProvider provider = new(Options(proxy));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);
        IRGBDevice device = provider.Devices.Single();
        SetColors(surface, device, Rgb(1, 0, 0), Rgb(1, 0, 0), Rgb(1, 0, 0));
        await proxy.WaitForAsync(x => x.Contains("FF0000FF0000FF0000", StringComparison.Ordinal));

        await provider.ReleaseControlAsync();

        Assert.AreEqual(DeviceConnectionState.Suspended, device.ConnectionState);
        Assert.IsNull(proxy.GetOwner(handle));
        Assert.IsTrue(proxy.Received.Any(x => IsRequest(x.Line, "release", handle)));

        int seen = proxy.Received.Count;
        await provider.ResumeControlAsync();

        Assert.AreEqual(DeviceConnectionState.Connected, device.ConnectionState);
        Assert.AreEqual(CLIENT, proxy.GetOwner(handle));

        // The colors are sent again, nothing changed
        surface.Update();
        await WaitUntilAsync(() => proxy.GetColors(handle, seen).Contains("FF0000FF0000FF0000"));
    }

    [TestMethod]
    public async Task AStopEndsAReleasedControl()
    {
        await using TestDynamicLightingProxy proxy = new();
        int handle = await proxy.PlugAsync(Keyboard());
        await using DynamicLightingDeviceProvider provider = new(Options(proxy));
        await provider.StartAsync();

        // The devices are claimed in the background
        await WaitUntilAsync(() => proxy.GetOwner(handle) == CLIENT);
        await provider.ReleaseControlAsync();

        // A claim answered during the release is released once the answer arrives
        await WaitUntilAsync(() => proxy.GetOwner(handle) == null);

        await provider.StopAsync();
        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(DeviceConnectionState.Connected, result.Devices.Single().ConnectionState);
        await WaitUntilAsync(() => proxy.GetOwner(handle) == CLIENT);
    }

    [TestMethod]
    public async Task ADeviceTakenWhileReleasedIsDisconnectedUntilItsFree()
    {
        await using TestDynamicLightingProxy proxy = new();
        int handle = await proxy.PlugAsync(Keyboard());
        TestLogger logger = new();
        await using DynamicLightingDeviceProvider provider = new(Options(proxy), logger);
        await provider.StartAsync();
        IRGBDevice device = provider.Devices.Single();

        await provider.ReleaseControlAsync();
        await proxy.SetExternalOwnerAsync(handle, "Other App");
        await provider.ResumeControlAsync();

        await WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Disconnected);
        Assert.AreEqual(1, logger.Count(14003));

        await proxy.SetExternalOwnerAsync(handle, null);
        await WaitUntilAsync(() => (device.ConnectionState == DeviceConnectionState.Connected) && (proxy.GetOwner(handle) == CLIENT));
    }

    [TestMethod]
    public async Task ADeviceGoneBeforeItsClaimedIsNoError()
    {
        await using TestDynamicLightingProxy proxy = new() { UnplugOnClaim = true };
        await proxy.PlugAsync(Keyboard());
        TestLogger logger = new();
        await using DynamicLightingDeviceProvider provider = new(Options(proxy), logger);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        IRGBDevice device = provider.Devices.Single();
        await WaitUntilAsync(() => (device.ConnectionState == DeviceConnectionState.Disconnected) && (logger.Count(14007) == 1));
        Assert.IsFalse(logger.Entries.Any(x => x.Level >= LogLevel.Warning));

        proxy.UnplugOnClaim = false;
        int handle = await proxy.PlugAsync(Keyboard());
        await WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Connected);
        await WaitUntilAsync(() => proxy.GetOwner(handle) == CLIENT);
    }

    [TestMethod]
    public async Task AClaimMayTakeLongerThanARequest()
    {
        await using TestDynamicLightingProxy proxy = new();
        int handle = await proxy.PlugAsync(Keyboard());

        // Windows hands the device over to the proxy before it answers
        proxy.Answering = type => type == "claim" ? Task.Delay(500) : Task.CompletedTask;
        DynamicLightingDeviceProviderOptions options = Options(proxy);
        options.RequestTimeout = TimeSpan.FromMilliseconds(100);
        await using DynamicLightingDeviceProvider provider = new(options);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        Assert.AreEqual(DeviceConnectionState.Connected, result.Devices.Single().ConnectionState);
        await WaitUntilAsync(() => proxy.GetOwner(handle) == CLIENT);
        Assert.AreEqual(1, proxy.Received.Count(x => (string)JsonNode.Parse(x.Line)!["type"] == "hello"));
    }

    [TestMethod]
    public async Task AStopEndsAClaimThatWaits()
    {
        await using TestDynamicLightingProxy proxy = new();
        TaskCompletionSource answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        proxy.Answering = type => type == "claim" ? answer.Task : Task.CompletedTask;
        TestLogger logger = new();
        DynamicLightingDeviceProviderOptions options = Options(proxy);
        options.ClaimTimeout = Timeout.InfiniteTimeSpan;
        await using DynamicLightingDeviceProvider provider = new(options, logger);
        await provider.StartAsync();

        try
        {
            int handle = await proxy.PlugAsync(Keyboard());
            await proxy.WaitForAsync(x => IsRequest(x, "claim", handle));

            await provider.StopAsync().WaitAsync(WAIT_TIMEOUT);

            Assert.IsEmpty(provider.Devices);
            Assert.IsFalse(logger.Entries.Any(x => x.Level >= LogLevel.Error));
        }
        finally
        {
            answer.TrySetResult();
        }
    }

    [TestMethod]
    public async Task AStartDoesntWaitForTheClaims()
    {
        await using TestDynamicLightingProxy proxy = new();
        int keyboard = await proxy.PlugAsync(Keyboard());
        int pad = await proxy.PlugAsync(Keyboard("PAD"));
        TaskCompletionSource answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        proxy.Answering = type => type == "claim" ? answer.Task : Task.CompletedTask;
        DynamicLightingDeviceProviderOptions options = Options(proxy);
        options.ClaimTimeout = Timeout.InfiniteTimeSpan;
        options.StartTimeout = TimeSpan.FromSeconds(1);
        await using DynamicLightingDeviceProvider provider = new(options);

        try
        {
            ProviderStartResult result = await provider.StartAsync().WaitAsync(WAIT_TIMEOUT);

            Assert.AreEqual(ProviderState.Ready, result.State);
            Assert.IsEmpty(result.Problems);
            Assert.HasCount(2, result.Devices);
            Assert.IsNull(proxy.GetOwner(keyboard));
        }
        finally
        {
            answer.TrySetResult();
        }

        await WaitUntilAsync(() => (proxy.GetOwner(keyboard) == CLIENT) && (proxy.GetOwner(pad) == CLIENT));
    }

    [TestMethod]
    public async Task TheColorsAreSentOnceTheClaimIsAnswered()
    {
        await using TestDynamicLightingProxy proxy = new();
        int handle = await proxy.PlugAsync(Keyboard());
        TaskCompletionSource answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        proxy.Answering = type => type == "claim" ? answer.Task : Task.CompletedTask;
        DynamicLightingDeviceProviderOptions options = Options(proxy);
        options.ClaimTimeout = Timeout.InfiniteTimeSpan;
        await using DynamicLightingDeviceProvider provider = new(options);
        await using RGBSurface surface = TestSurface.Create();

        try
        {
            await surface.AddProviderAsync(provider);
            await proxy.WaitForAsync(x => IsRequest(x, "claim", handle));

            // One frame only, nothing renders after it
            SetColors(surface, provider.Devices.Single(), Rgb(1, 0, 0), Rgb(1, 0, 0), Rgb(1, 0, 0));
            await Task.Delay(50);
            Assert.IsEmpty(proxy.GetColors(handle));
        }
        finally
        {
            answer.TrySetResult();
        }

        await WaitUntilAsync(() => proxy.GetColors(handle).Contains("FF0000FF0000FF0000"));
    }

    [TestMethod]
    public async Task AClaimAnsweredAfterTheReleaseIsGivenBack()
    {
        await using TestDynamicLightingProxy proxy = new();
        int handle = await proxy.PlugAsync(Keyboard());
        TaskCompletionSource answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        proxy.Answering = type => type == "claim" ? answer.Task : Task.CompletedTask;
        DynamicLightingDeviceProviderOptions options = Options(proxy);
        options.ClaimTimeout = Timeout.InfiniteTimeSpan;
        await using DynamicLightingDeviceProvider provider = new(options);

        try
        {
            await provider.StartAsync();
            await proxy.WaitForAsync(x => IsRequest(x, "claim", handle));

            await provider.ReleaseControlAsync().WaitAsync(WAIT_TIMEOUT);
            Assert.AreEqual(DeviceConnectionState.Suspended, provider.Devices.Single().ConnectionState);
        }
        finally
        {
            answer.TrySetResult();
        }

        await proxy.WaitForAsync(x => IsRequest(x, "release", handle));
        await WaitUntilAsync(() => proxy.GetOwner(handle) == null);

        proxy.Answering = null;
        await provider.ResumeControlAsync();
        Assert.AreEqual(DeviceConnectionState.Connected, provider.Devices.Single().ConnectionState);
        Assert.AreEqual(CLIENT, proxy.GetOwner(handle));
    }

    [TestMethod]
    public async Task ClaimsThatWaitForTheirTurnAreDroppedByARelease()
    {
        await using TestDynamicLightingProxy proxy = new();
        await proxy.PlugAsync(Keyboard());
        await proxy.PlugAsync(Keyboard("PAD"));
        TaskCompletionSource answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        proxy.Answering = type => type == "claim" ? answer.Task : Task.CompletedTask;
        DynamicLightingDeviceProviderOptions options = Options(proxy);
        options.ClaimTimeout = Timeout.InfiniteTimeSpan;
        await using DynamicLightingDeviceProvider provider = new(options);

        int claimed;
        try
        {
            await provider.StartAsync();

            // The second claim waits for the answer to the first one
            claimed = (int)JsonNode.Parse(await proxy.WaitForAsync(x => (string)JsonNode.Parse(x)!["type"] == "claim"))!["device"];
            await provider.ReleaseControlAsync().WaitAsync(WAIT_TIMEOUT);
        }
        finally
        {
            answer.TrySetResult();
        }

        await proxy.WaitForAsync(x => IsRequest(x, "release", claimed));
        await WaitUntilAsync(() => proxy.GetOwner(claimed) == null);
        await Task.Delay(200);

        Assert.AreEqual(1, proxy.Received.Count(x => (string)JsonNode.Parse(x.Line)!["type"] == "claim"));
    }

    [TestMethod]
    public async Task ADeviceReboundWhileItsClaimIsAnsweredUsesTheNewHandle()
    {
        await using TestDynamicLightingProxy proxy = new();
        int handle = await proxy.PlugAsync(Keyboard());
        TaskCompletionSource answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        proxy.Answering = type => type == "claim" ? answer.Task : Task.CompletedTask;
        DynamicLightingDeviceProviderOptions options = Options(proxy);
        options.ClaimTimeout = Timeout.InfiniteTimeSpan;
        TestLogger logger = new();
        await using DynamicLightingDeviceProvider provider = new(options, logger);
        await using RGBSurface surface = TestSurface.Create();
        int replugged;

        try
        {
            await surface.AddProviderAsync(provider);
            IRGBDevice device = provider.Devices.Single();
            await proxy.WaitForAsync(x => IsRequest(x, "claim", handle));

            await proxy.UnplugAsync(handle);
            await WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Disconnected);
            replugged = await proxy.PlugAsync(Keyboard());
            await WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Connected);
        }
        finally
        {
            answer.TrySetResult();
        }

        await WaitUntilAsync(() => proxy.GetOwner(replugged) == CLIENT);
        SetColors(surface, provider.Devices.Single(), Rgb(0, 0, 1), Rgb(0, 0, 1), Rgb(0, 0, 1));
        await WaitUntilAsync(() => proxy.GetColors(replugged).Contains("0000FF0000FF0000FF"));
        Assert.IsFalse(logger.Entries.Any(x => x.Level >= LogLevel.Warning));
    }

    [TestMethod]
    public async Task ADeviceRemovedWhileItsClaimIsAnsweredStaysRemoved()
    {
        await using TestDynamicLightingProxy proxy = new();
        int handle = await proxy.PlugAsync(Keyboard());
        TaskCompletionSource answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        proxy.Answering = type => type == "claim" ? answer.Task : Task.CompletedTask;
        DynamicLightingDeviceProviderOptions options = Options(proxy);
        options.ClaimTimeout = Timeout.InfiniteTimeSpan;
        TestLogger logger = new();
        await using DynamicLightingDeviceProvider provider = new(options, logger);

        try
        {
            await provider.StartAsync();
            IRGBDevice device = provider.Devices.Single();
            await proxy.WaitForAsync(x => IsRequest(x, "claim", handle));

            await proxy.UnplugAsync(handle);
            await WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Disconnected);
            Assert.IsTrue(provider.Remove(device));
        }
        finally
        {
            answer.TrySetResult();
        }

        await WaitUntilAsync(() => logger.Count(14007) == 1);
        Assert.IsEmpty(provider.Devices);
        Assert.IsFalse(logger.Entries.Any(x => x.Level >= LogLevel.Warning));

        int replugged = await proxy.PlugAsync(Keyboard());
        await WaitUntilAsync(() => (provider.Devices.Length == 1) && (proxy.GetOwner(replugged) == CLIENT));
    }

    [TestMethod]
    public async Task ADeviceWhoseClaimFailedDepartsAndReturns()
    {
        await using TestDynamicLightingProxy proxy = new();
        int handle = await proxy.PlugAsync(Keyboard());

        // Another app takes the device while the proxy answers the claim
        bool isTaken = false;
        proxy.Answering = async type =>
        {
            if ((type != "claim") || isTaken) return;

            isTaken = true;
            await proxy.SetExternalOwnerAsync(handle, "Other App");
        };
        TestLogger logger = new();
        await using DynamicLightingDeviceProvider provider = new(Options(proxy), logger);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        IRGBDevice device = provider.Devices.Single();
        await WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Disconnected);
        Assert.AreEqual(1, logger.Count(14008));

        await proxy.SetExternalOwnerAsync(handle, null);
        await WaitUntilAsync(() => (device.ConnectionState == DeviceConnectionState.Connected) && (proxy.GetOwner(handle) == CLIENT));
    }

    [TestMethod]
    public async Task ADeviceWithAnotherNameIsReplaced()
    {
        await using TestDynamicLightingProxy proxy = new();
        int handle = await proxy.PlugAsync(Keyboard() with { Name = "HID-compliant device" });
        await using DynamicLightingDeviceProvider provider = new(Options(proxy));
        await provider.StartAsync();
        IRGBDevice generic = provider.Devices.Single();

        await proxy.UnplugAsync(handle);
        await WaitUntilAsync(() => generic.ConnectionState == DeviceConnectionState.Disconnected);
        await proxy.PlugAsync(Keyboard());

        await WaitUntilAsync(() => provider.Devices is [{ ConnectionState: DeviceConnectionState.Connected } device] && (device != generic));
        Assert.AreEqual("Dynamic Lighting Test Keyboard", provider.Devices.Single().DeviceInfo.DeviceName);
    }

    [TestMethod]
    public async Task ADeviceWhoseKeysMovedToOtherLampsIsReplaced()
    {
        await using TestDynamicLightingProxy proxy = new();
        int handle = await proxy.PlugAsync(Keyboard());
        await using DynamicLightingDeviceProvider provider = new(Options(proxy));
        await provider.StartAsync();
        IRGBDevice before = provider.Devices.Single();

        await proxy.UnplugAsync(handle);
        await WaitUntilAsync(() => before.ConnectionState == DeviceConnectionState.Disconnected);
        await proxy.PlugAsync(Keyboard() with { Lamps = [new TestLamp(30, 10, 0x05), new TestLamp(10, 10, 0x04), new TestLamp(50, 10)] });

        await WaitUntilAsync(() => provider.Devices is [{ ConnectionState: DeviceConnectionState.Connected } device] && (device != before));
    }

    [TestMethod]
    public async Task ADeviceThatIsNotShownIsLogged()
    {
        await using TestDynamicLightingProxy proxy = new();
        int handle = await proxy.PlugAsync(Keyboard());
        FakeTimeProvider time = new();
        TestLogger logger = new();
        DynamicLightingDeviceProviderOptions options = Options(proxy);
        options.TimeProvider = time;
        await using DynamicLightingDeviceProvider provider = new(options, logger);
        await provider.StartAsync();

        await proxy.SetAvailableAsync(handle, false);
        await WaitUntilAsync(() => logger.Count(14004) == 1);
        Assert.AreEqual(0, logger.Count(14005));

        time.Advance(TimeSpan.FromSeconds(10));
        await WaitUntilAsync(() => logger.Count(14005) == 1);

        await proxy.SetAvailableAsync(handle, true);
        await WaitUntilAsync(() => logger.Count(14004) == 2);
        Assert.AreEqual(DeviceConnectionState.Connected, provider.Devices.Single().ConnectionState);

        // Shown again, the warning does not come
        await proxy.SetAvailableAsync(handle, false);
        await proxy.SetAvailableAsync(handle, true);
        await WaitUntilAsync(() => logger.Count(14004) == 4);
        time.Advance(TimeSpan.FromSeconds(10));
        await Task.Delay(50);
        Assert.AreEqual(1, logger.Count(14005));
    }

    [TestMethod]
    public async Task SendingColorsDoesNotAllocate()
    {
        await using TestDynamicLightingProxy proxy = new();
        int handle = await proxy.PlugAsync(Keyboard());
        await using ProxyClient client = await ProxyClient.ConnectAsync(proxy.PipeName, "Test", TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2),
                                                                        TimeSpan.FromSeconds(2), TimeProvider.System, new NullHandler(), CancellationToken.None);
        await client.ClaimAsync(handle, () => true, CancellationToken.None);

        byte[] rgb = new byte[9];
        byte[] line = new byte[ProxyProtocol.GetColorsLength(3)];
        void Send(int i)
        {
            rgb[0] = (byte)i;
            int length = ProxyProtocol.WriteColors(line, handle, rgb);
            client.Send(line.AsSpan(0, length));
        }

        for (int i = 0; i < 50; i++)
            Send(i);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++)
            Send(i);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(0, allocated);
        await WaitUntilAsync(() => proxy.GetColors(handle).Count() == 250);
        Assert.AreEqual("C70000000000000000", proxy.GetColors(handle).Last());
    }

    #endregion

    private sealed class NullHandler : IProxyClientHandler
    {
        public void OnDeviceAdded(ProxyClient client, ProxyDevice device) { }

        public void OnDeviceRemoved(ProxyClient client, ProxyDevice device) { }

        public void OnDeviceChanged(ProxyClient client, ProxyDevice device) { }

        public void OnError(ProxyClient client, ProxyMessage error) { }

        public void OnClosed(ProxyClient client, Exception reason) { }
    }
}
