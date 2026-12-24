using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading.Tasks;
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

    private static WootingGrpcDeviceProviderOptions Options(TestWootingService service)
        => new()
           {
               Address = service.Address,
               SessionRetry = { InitialDelay = TimeSpan.FromMilliseconds(50), MaxDelay = TimeSpan.FromMilliseconds(50) },
               Watch = { Debounce = TimeSpan.Zero, PollInterval = TimeSpan.FromMilliseconds(50) }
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
    public void ControlCharactersAreNoPartOfTheKey()
    {
        WootingGrpcDeviceDescriptor[] descriptors = [.. WootingGrpcDeviceDescriptor.Describe("WootingGrpc", [
            TestWootingService.Device(7, "", RgbDeviceType.SixtyPercent, "Wooting 60HE"),
            TestWootingService.Device(8, "A02\u0001", RgbDeviceType.SixtyPercent, "Wooting\u007F 60HE")
        ])];

        CollectionAssert.AreEqual(new[] { "model:Wooting 60HE/0", "model:Wooting 60HE/1" }, descriptors.Select(x => x.Id.HardwareKey).ToArray());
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
        await using TestWootingService service = new();
        service.SetDevices(TestWootingService.Device(1, "SERIAL1"), TestWootingService.Device(2, "SERIAL2", RgbDeviceType.ThreeKey, "Wooting UwU RGB"));
        await using WootingGrpcDeviceProvider provider = new(Options(service));

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        CollectionAssert.AreEquivalent(new[] { "serial:SERIAL1", "serial:SERIAL2" }, result.Devices.Select(x => x.Id.HardwareKey).ToArray());

        IRGBDevice keyboard = result.Devices.Single(x => x.Id.HardwareKey == "serial:SERIAL1");
        Assert.IsInstanceOfType<WootingRGBDevice>(keyboard);

        // The service does not tell the profile
        Assert.IsFalse(((WootingRGBDevice)keyboard).TryGetActiveProfile(out _));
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
        await using TestWootingService service = new();
        service.SetDevices(TestWootingService.Device(1, "SERIAL1"));
        await using WootingGrpcDeviceProvider provider = new(Options(service));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);
        IRGBDevice keyboard = provider.Devices.Single();

        SetColor(surface, keyboard, new Color(1, 1f, 0.5f, 0));
        await WaitUntilAsync(() => LastColors(service, 1) != null);

        byte[] colors = LastColors(service, 1)!.Colors!;
        Assert.HasCount(6 * 21 * 4, colors);

        // Escape is at (0, 0), the left arrow at (5, 14); (0, 1) has no key
        CollectionAssert.AreEqual(new byte[] { 255, 128, 0, 0 }, colors[..4]);
        CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 0 }, colors[4..8]);
        int arrowLeft = ((5 * 21) + 14) * 4;
        CollectionAssert.AreEqual(new byte[] { 255, 128, 0, 0 }, colors[arrowLeft..(arrowLeft + 4)]);
    }

    [TestMethod]
    public async Task AnUnavailableServiceIsConnectedAgain()
    {
        await using TestWootingService service = new();
        service.SetDevices(TestWootingService.Device(1, "SERIAL1"));
        await using WootingGrpcDeviceProvider provider = new(Options(service));
        ConcurrentQueue<ProviderState> states = new();
        provider.StateChanged += (_, args) => states.Enqueue(args.NewState);
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);
        IRGBDevice keyboard = provider.Devices.Single();

        // The service restarts and reports the device with another id
        await service.StopAsync();
        SetColor(surface, keyboard, new Color(1, 1f, 0, 0));
        await WaitUntilAsync(() => states.Contains(ProviderState.Lost));

        service.SetDevices(TestWootingService.Device(5, "SERIAL1"));
        service.Start();
        await WaitUntilAsync(() => (provider.State == ProviderState.Ready) && (keyboard.ConnectionState == DeviceConnectionState.Connected));

        Assert.AreSame(keyboard, provider.Devices.Single());
        Assert.AreEqual(1, Count(service, "Initialize", 5));

        // A rebound device sends all its LEDs again, to its new id
        await WaitUntilAsync(() => LastColors(service, 5) != null);
        Assert.AreEqual(255, LastColors(service, 5)!.Colors![0]);
    }

    [TestMethod]
    public async Task AReturningDeviceTheServiceDoesNotKnowYetIsKept()
    {
        await using TestWootingService service = new();
        service.SetDevices(TestWootingService.Device(1, "SERIAL1"));
        WootingGrpcDeviceProviderOptions options = Options(service);
        options.Watch.ReconnectRetry.InitialDelay = TimeSpan.FromMilliseconds(20);
        await using WootingGrpcDeviceProvider provider = new(options);
        await provider.StartAsync();
        IRGBDevice device = provider.Devices.Single();

        service.SetDevices();
        await WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Disconnected);

        service.RefusesControl = true;
        service.SetDevices(TestWootingService.Device(2, "SERIAL1"));
        await WaitUntilAsync(() => Count(service, "Initialize", 2) >= 3);
        Assert.AreSame(device, provider.Devices.Single());
        Assert.AreEqual(DeviceConnectionState.Disconnected, device.ConnectionState);

        service.RefusesControl = false;
        await WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Connected);
        Assert.AreSame(device, provider.Devices.Single());
    }

    [TestMethod]
    public async Task WithoutTheServiceTheProviderIsUnavailable()
    {
        await using TestWootingService service = new();
        await service.StopAsync();
        WootingGrpcDeviceProviderOptions options = Options(service);
        options.SessionRetry.Enabled = false;
        await using WootingGrpcDeviceProvider provider = new(options);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Unavailable, result.State);
        Assert.AreEqual(ProviderProblemKind.ServiceUnavailable, result.Problems.Single().Kind);
        Assert.IsEmpty(result.Devices);
    }

    [TestMethod]
    public async Task TheControlIsHandedOverPerDevice()
    {
        await using TestWootingService service = new();
        service.SetDevices(TestWootingService.Device(1, "SERIAL1"));
        await using WootingGrpcDeviceProvider provider = new(Options(service));
        await provider.StartAsync();

        await provider.ReleaseControlAsync();
        Assert.AreEqual(1, Count(service, "Close", 1));

        await provider.ResumeControlAsync();
        Assert.AreEqual(2, Count(service, "Initialize", 1));
    }

    [TestMethod]
    public async Task TheControlIsResumedWhileADeviceIsMissing()
    {
        await using TestWootingService service = new();
        service.SetDevices(TestWootingService.Device(1, "SERIAL1"), TestWootingService.Device(2, "SERIAL2"), TestWootingService.Device(3, "SERIAL3"));
        await using WootingGrpcDeviceProvider provider = new(Options(service));
        await provider.StartAsync();
        IRGBDevice unplugged = provider.Devices.Single(x => x.Id.HardwareKey == "serial:SERIAL1");

        service.SetDevices(TestWootingService.Device(2, "SERIAL2"), TestWootingService.Device(3, "SERIAL3"));
        await WaitUntilAsync(() => unplugged.ConnectionState == DeviceConnectionState.Disconnected);
        await provider.ReleaseControlAsync();

        // The second one is gone as well, but not reported yet
        service.LostDevice = 2;
        await provider.ResumeControlAsync();

        Assert.AreEqual(1, Count(service, "Initialize", 1));
        Assert.AreEqual(2, Count(service, "Initialize", 2));
        Assert.AreEqual(2, Count(service, "Initialize", 3));
        Assert.AreEqual(DeviceConnectionState.Connected, provider.Devices.Single(x => x.Id.HardwareKey == "serial:SERIAL3").ConnectionState);
    }

    [TestMethod]
    public async Task EveryWriteHasItsOwnColors()
    {
        await using TestWootingService service = new();
        service.SetDevices(TestWootingService.Device(1, "SERIAL1"));
        await using WootingGrpcDeviceProvider provider = new(Options(service));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);
        IRGBDevice keyboard = provider.Devices.Single();

        for (byte i = 1; i <= 10; i++)
        {
            byte value = i;
            SetColor(surface, keyboard, Color.FromRgb(value, 0, 0));
            await WaitUntilAsync(() => LastColors(service, 1)?.Colors[0] == value);

            byte[] colors = LastColors(service, 1)!.Colors;
            CollectionAssert.AreEqual(new byte[] { value, 0, 0, 0, 0, 0, 0, 0 }, colors[..8]);
        }
    }

    [TestMethod]
    public async Task AReleasedControlIsNotTakenByNewDevices()
    {
        await using TestWootingService service = new();
        await using WootingGrpcDeviceProvider provider = new(Options(service));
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
