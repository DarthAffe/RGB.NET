using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading.Tasks;
using Grpc.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.Wooting;
using WootingRgbSdk;

namespace RGB.NET.Devices.Tests.Wooting;

[TestClass]
public class WootingGrpcDeviceProviderTest
{
    #region Constants

    private static readonly TimeSpan WAIT_TIMEOUT = TimeSpan.FromSeconds(5);

    #endregion

    #region Helper

    private static WootingGrpcDeviceProviderOptions Options()
        => new()
           {
               SessionRetry = { InitialDelay = TimeSpan.FromMilliseconds(50), MaxDelay = TimeSpan.FromMilliseconds(50) },
               Watch = { Debounce = TimeSpan.Zero, PollInterval = TimeSpan.FromMilliseconds(50) }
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

    private static void SetColor(RGBSurface surface, IRGBDevice device, Color color)
    {
        device.Submit([.. Enumerable.Repeat(color, device.Leds.Count)]);
        surface.Update();
    }

    private static int Count(TestWootingService service, string method, ulong id) => service.Calls.Count(x => (x.Method == method) && (x.Id == id));

    private static TestWootingService.Call LastColors(TestWootingService service, ulong id) => service.Calls.LastOrDefault(x => (x.Method == "SetColors") && (x.Id == id));

    #endregion

    #region Tests

    [TestMethod]
    public void TheOptionsAreValidated()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new WootingGrpcDeviceProvider(new WootingGrpcDeviceProviderOptions { Address = null! }));
        Assert.ThrowsExactly<ArgumentException>(() => new WootingGrpcDeviceProvider(new WootingGrpcDeviceProviderOptions { Address = new Uri("/rgb", UriKind.Relative) }));
        Assert.ThrowsExactly<ArgumentException>(() => new WootingGrpcDeviceProvider(new WootingGrpcDeviceProviderOptions { Address = new Uri("ftp://127.0.0.1") }));
        Assert.ThrowsExactly<ArgumentException>(() => new WootingGrpcDeviceProvider(new WootingGrpcDeviceProviderOptions { RequestTimeout = TimeSpan.Zero }));
    }

    [TestMethod]
    public void TheSerialIsTheKey()
    {
        WootingGrpcDeviceDescriptor[] descriptors = [.. WootingGrpcDeviceDescriptor.Describe("WootingGrpc", [
            TestWootingService.Device(7, "A02B2133W031H00123"),
            TestWootingService.Device(8, " ", RgbDeviceType.SixtyPercent, "Wooting 60HE", RgbDeviceLayout.AnsiSplitSpacebar),
            TestWootingService.Device(9, "", RgbDeviceType.SixtyPercent, "Wooting 60HE"),
            TestWootingService.Device(10, "unsupported", RgbDeviceType.None)
        ])];

        CollectionAssert.AreEqual(new[] { "serial:A02B2133W031H00123", "model:Wooting 60HE/0", "model:Wooting 60HE/1" }, descriptors.Select(x => x.Id.HardwareKey).ToArray());
        CollectionAssert.AreEqual(new ulong[] { 7, 8, 9 }, descriptors.Select(x => x.ServiceId).ToArray());
        CollectionAssert.AreEqual(new[] { "A02B2133W031H00123", null, null }, descriptors.Select(x => x.SerialNumber).ToArray());

        Assert.AreEqual((WootingDeviceType.Keyboard, WootingLayoutType.ISO), (descriptors[0].WootingDeviceType, descriptors[0].PhysicalLayout));
        Assert.AreEqual((WootingDeviceType.KeyboardSixtyPercent, WootingLayoutType.ANSI_SPLIT_SPACEBAR), (descriptors[1].WootingDeviceType, descriptors[1].PhysicalLayout));
    }

    [TestMethod]
    [DataRow((int)RgbDeviceType.Tkl, WootingDeviceType.KeyboardTKL)]
    [DataRow((int)RgbDeviceType.FullSize, WootingDeviceType.Keyboard)]
    [DataRow((int)RgbDeviceType.SixtyPercent, WootingDeviceType.KeyboardSixtyPercent)]
    [DataRow((int)RgbDeviceType.ThreeKey, WootingDeviceType.Keypad3Keys)]
    [DataRow((int)RgbDeviceType.EighyPercent, WootingDeviceType.KeyboardEightyPercent)]
    public void TheServiceUsesTheDeviceTypesOfTheSdk(int type, WootingDeviceType expected)
        => Assert.AreEqual(expected, WootingGrpcDeviceDescriptor.Describe("WootingGrpc", [TestWootingService.Device(1, "S", (RgbDeviceType)type)]).Single().WootingDeviceType);

    [TestMethod]
    [DataRow((int)RgbDeviceLayout.Unknown, WootingLayoutType.Unknown)]
    [DataRow((int)RgbDeviceLayout.Ansi, WootingLayoutType.ANSI)]
    [DataRow((int)RgbDeviceLayout.Iso, WootingLayoutType.ISO)]
    [DataRow((int)RgbDeviceLayout.Jis, WootingLayoutType.JIS)]
    [DataRow((int)RgbDeviceLayout.AnsiSplitSpacebar, WootingLayoutType.ANSI_SPLIT_SPACEBAR)]
    [DataRow((int)RgbDeviceLayout.IsoSplitSpacebar, WootingLayoutType.ISO_SPLIT_SPACEBAR)]
    public void TheServiceUsesTheLayoutsOfTheSdk(int layout, WootingLayoutType expected)
        => Assert.AreEqual(expected, WootingGrpcDeviceDescriptor.Describe("WootingGrpc", [TestWootingService.Device(1, "S", layout: (RgbDeviceLayout)layout)]).Single().PhysicalLayout);

    [TestMethod]
    public async Task TheDevicesOfTheServiceAreLoaded()
    {
        TestWootingService service = new();
        service.SetDevices(TestWootingService.Device(1, "SERIAL1"), TestWootingService.Device(2, "SERIAL2", RgbDeviceType.ThreeKey, "Wooting UwU RGB"));
        await using WootingGrpcDeviceProvider provider = new(Options(), null, service.CreateInvoker);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        CollectionAssert.AreEquivalent(new[] { "serial:SERIAL1", "serial:SERIAL2" }, result.Devices.Select(x => x.Id.HardwareKey).ToArray());

        IRGBDevice keyboard = result.Devices.Single(x => x.Id.HardwareKey == "serial:SERIAL1");
        Assert.IsInstanceOfType<WootingRGBDevice>(keyboard);
        Assert.AreEqual(RGBDeviceType.Keyboard, keyboard.DeviceInfo.DeviceType);
        Assert.AreEqual("Wooting Two HE", keyboard.DeviceInfo.DeviceName);
        Assert.AreEqual("Wooting Two HE", keyboard.DeviceInfo.Model);
        Assert.AreEqual("SERIAL1", ((WootingRGBDeviceInfo)keyboard.DeviceInfo).SerialNumber);
        Assert.AreEqual(KeyboardLayoutType.ISO, ((IKeyboardDeviceInfo)keyboard.DeviceInfo).Layout);

        IRGBDevice keypad = result.Devices.Single(x => x.Id.HardwareKey == "serial:SERIAL2");
        Assert.IsInstanceOfType<WootingRGBDevice>(keypad);
        Assert.AreEqual(RGBDeviceType.Keypad, keypad.DeviceInfo.DeviceType);
        Assert.AreEqual("Wooting UwU RGB", keypad.DeviceInfo.DeviceName);

        Assert.AreEqual(1, Count(service, "Initialize", 1));
        Assert.AreEqual(1, Count(service, "Initialize", 2));
    }

    [TestMethod]
    public async Task TheWholeMatrixIsSentAsRgba()
    {
        TestWootingService service = new();
        service.SetDevices(TestWootingService.Device(1, "SERIAL1"));
        await using WootingGrpcDeviceProvider provider = new(Options(), null, service.CreateInvoker);
        await using RGBSurface surface = new();
        await surface.AddProviderAsync(provider);
        IRGBDevice keyboard = provider.Devices.Single();

        SetColor(surface, keyboard, new Color(1, 1f, 0.5f, 0));
        await WaitUntilAsync(() => LastColors(service, 1) != null);

        byte[] colors = LastColors(service, 1)!.Colors!;
        Assert.HasCount(6 * 21 * 4, colors);

        // escape is at (0, 0), the left arrow at (5, 14); (0, 1) has no key
        CollectionAssert.AreEqual(new byte[] { 255, 128, 0, 0 }, colors[..4]);
        CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 0 }, colors[4..8]);
        int arrowLeft = ((5 * 21) + 14) * 4;
        CollectionAssert.AreEqual(new byte[] { 255, 128, 0, 0 }, colors[arrowLeft..(arrowLeft + 4)]);
    }

    [TestMethod]
    public async Task AnUnavailableServiceIsConnectedAgain()
    {
        TestWootingService service = new();
        service.SetDevices(TestWootingService.Device(1, "SERIAL1"));
        await using WootingGrpcDeviceProvider provider = new(Options(), null, service.CreateInvoker);
        ConcurrentQueue<ProviderState> states = new();
        provider.StateChanged += (_, args) => states.Enqueue(args.NewState);
        await using RGBSurface surface = new();
        await surface.AddProviderAsync(provider);
        IRGBDevice keyboard = provider.Devices.Single();

        // the service restarted and reports the device with another id
        service.Fail = (method, id) => (method == "SetColors") && (id == 1) ? StatusCode.Unavailable : null;
        service.SetDevices(TestWootingService.Device(5, "SERIAL1"));
        SetColor(surface, keyboard, new Color(1, 1f, 0, 0));
        await WaitUntilAsync(() => states.Contains(ProviderState.Lost));

        await WaitUntilAsync(() => (provider.State == ProviderState.Ready) && (keyboard.ConnectionState == DeviceConnectionState.Connected));

        Assert.AreEqual(2, service.ConnectionCount);
        Assert.AreSame(keyboard, provider.Devices.Single());
        Assert.AreEqual(1, Count(service, "Initialize", 5));

        // a rebound device sends all its LEDs again, to its new id
        await WaitUntilAsync(() => LastColors(service, 5) != null);
        Assert.AreEqual(255, LastColors(service, 5)!.Colors![0]);
    }

    [TestMethod]
    public async Task AMissingDeviceIsDisconnected()
    {
        TestWootingService service = new();
        service.SetDevices(TestWootingService.Device(1, "SERIAL1"));
        await using WootingGrpcDeviceProvider provider = new(Options(), null, service.CreateInvoker);
        await using RGBSurface surface = new();
        await surface.AddProviderAsync(provider);
        IRGBDevice keyboard = provider.Devices.Single();

        // unplugged, so the next poll doesn't report it again
        service.SetDevices();
        service.Fail = (method, _) => method == "SetColors" ? StatusCode.NotFound : null;
        SetColor(surface, keyboard, new Color(1, 1f, 0, 0));

        await WaitUntilAsync(() => keyboard.ConnectionState == DeviceConnectionState.Disconnected);
        Assert.AreEqual(ProviderState.Ready, provider.State);
    }

    [TestMethod]
    public async Task WithoutTheServiceTheProviderIsUnavailable()
    {
        TestWootingService service = new() { Fail = (_, _) => StatusCode.Unavailable };
        WootingGrpcDeviceProviderOptions options = Options();
        options.SessionRetry.Enabled = false;
        await using WootingGrpcDeviceProvider provider = new(options, null, service.CreateInvoker);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Unavailable, result.State);
        Assert.IsEmpty(result.Devices);
    }

    [TestMethod]
    public async Task TheControlIsHandedOverPerDevice()
    {
        TestWootingService service = new();
        service.SetDevices(TestWootingService.Device(1, "SERIAL1"));
        await using WootingGrpcDeviceProvider provider = new(Options(), null, service.CreateInvoker);
        await provider.StartAsync();

        await provider.ReleaseControlAsync();
        Assert.AreEqual(1, Count(service, "Close", 1));

        await provider.ResumeControlAsync();
        Assert.AreEqual(2, Count(service, "Initialize", 1));
    }

    [TestMethod]
    public async Task StoppingGivesTheControlBack()
    {
        TestWootingService service = new();
        service.SetDevices(TestWootingService.Device(1, "SERIAL1"));
        WootingGrpcDeviceProvider provider = new(Options(), null, service.CreateInvoker);
        await provider.StartAsync();

        await provider.DisposeAsync();

        Assert.AreEqual(1, Count(service, "Close", 1));
    }

    [TestMethod]
    public async Task AReleasedControlIsNotTakenByNewDevices()
    {
        TestWootingService service = new();
        await using WootingGrpcDeviceProvider provider = new(Options(), null, service.CreateInvoker);
        await provider.StartAsync();
        await provider.ReleaseControlAsync();

        service.SetDevices(TestWootingService.Device(1, "SERIAL1"));
        await WaitUntilAsync(() => provider.Devices.Length == 1);

        Assert.AreEqual(0, Count(service, "Initialize", 1));
        Assert.AreEqual(DeviceConnectionState.Suspended, provider.Devices.Single().ConnectionState);

        await provider.ResumeControlAsync();
        Assert.AreEqual(1, Count(service, "Initialize", 1));
    }

    [TestMethod]
    public void TheProviderStartsStopped()
    {
        using WootingGrpcDeviceProvider provider = new();

        Assert.AreEqual("WootingGrpc", provider.Name);
        Assert.AreEqual(ProviderState.Stopped, provider.State);
        Assert.IsTrue(provider.SupportsControlHandoff);
    }

    #endregion
}
