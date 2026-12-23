using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.Razer;
using RGB.NET.Devices.Razer.Native;
using RGB.NET.Devices.Tests.Contract;
using RGB.NET.HID;

namespace RGB.NET.Devices.Tests.Razer;

[TestClass]
public class RazerDeviceProviderTest
{
    #region Helper

    private static RazerDeviceDescriptor Descriptor(RazerEndpointType endpoint, LedMapping<int> mapping, string model = "Test")
        => new("Razer", RGBDeviceType.Unknown, model, new RazerDeviceData(mapping, endpoint));

    private static RazerDeviceProviderOptions Options(FakeRzChromaSDK sdk)
        => new()
           {
               LibrarySearchPaths = { sdk.Path },
               Detection = HidDetectionModes.None,
               Watch = { Debounce = TimeSpan.Zero }
           };

    private static async Task<ImmutableArray<RazerDeviceDescriptor>> GetFirstSnapshotAsync(IDeviceWatcher<RazerDeviceDescriptor> watcher)
    {
        await foreach (DeviceEvent<RazerDeviceDescriptor> deviceEvent in watcher.WatchAsync(CancellationToken.None))
            if (deviceEvent is DeviceEvent<RazerDeviceDescriptor>.Snapshot snapshot)
                return snapshot.Present;

        throw new InvalidOperationException("The watcher ended without a snapshot.");
    }

    #endregion

    #region Tests

    [TestMethod]
    public async Task AMousepadUsesTheMappingOfItsDefinition()
    {
        const int PRODUCT_ID = 0x7FF0;

        using FakeRzChromaSDK sdk = new();
        using TestHidDeviceList devices = new();
        devices.Add(new TestHidDevice(RazerDeviceDefinitions.VENDOR_ID, PRODUCT_ID));

        LedMapping<int> mapping = new() { { LedId.Mousepad1, 3 } };
        HidDeviceDefinitions<RazerDeviceData> definitions = new([new HidDeviceDefinition<RazerDeviceData>(RazerDeviceDefinitions.VENDOR_ID, PRODUCT_ID, RGBDeviceType.Mousepad, "Pad",
                                                                                                         new RazerDeviceData(mapping, RazerEndpointType.Mousepad))]);
        await using RazerDeviceProvider provider = new(new RazerDeviceProviderOptions
                                                       {
                                                           LibrarySearchPaths = { sdk.Path },
                                                           DeviceDefinitions = definitions,
                                                           Detection = HidDetectionModes.None,
                                                           Watch = { Debounce = TimeSpan.Zero }
                                                       });
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);

        IRGBDevice pad = provider.Devices.Single();
        CollectionAssert.AreEqual(new[] { LedId.Mousepad1 }, pad.Leds.Select(x => x.Id).ToArray());

        pad.Submit([ProviderFixture.COLOR]);
        surface.Update();
        for (int i = 0; (i < 500) && (sdk.GetShown(RazerEndpointType.Mousepad) is not { Length: > 3 } shown || (shown[3] != RazerFixture.RED)); i++)
            await Task.Delay(10);

        uint[] colors = sdk.GetShown(RazerEndpointType.Mousepad);
        Assert.AreEqual(RazerFixture.RED, colors[3]);
        Assert.AreEqual(1, colors.Count(x => x != 0));
    }

    [TestMethod]
    public void DevicesOfAnEndpointShareTheirId()
    {
        Assert.AreEqual(Descriptor(RazerEndpointType.Keyboard, LedMappings.Keyboard, "A").Id, Descriptor(RazerEndpointType.Keyboard, LedMappings.Keyboard, "B").Id);
        Assert.AreNotEqual(Descriptor(RazerEndpointType.Keyboard, LedMappings.Keyboard).Id, Descriptor(RazerEndpointType.Mouse, LedMappings.Mouse).Id);
    }

    [TestMethod]
    public void AKeyboardWithAnotherMappingHasAnotherSignature()
    {
        RazerDeviceDescriptor keyboard = Descriptor(RazerEndpointType.Keyboard, LedMappings.Keyboard);
        RazerDeviceDescriptor blade = Descriptor(RazerEndpointType.Keyboard, LedMappings.Blade);

        Assert.IsNotNull(keyboard.LedSignature);
        Assert.AreNotEqual(keyboard.LedSignature, blade.LedSignature);
        Assert.IsNull(Descriptor(RazerEndpointType.Headset, LedMappings.Headset).LedSignature);
    }

    [TestMethod]
    public async Task EmulatorDevicesAreOnlyAddedForMissingEndpoints()
    {
        RazerDeviceDescriptor keyboard = Descriptor(RazerEndpointType.Keyboard, LedMappings.Keyboard, "Keyboard");
        RazerDeviceDescriptor emulatorKeyboard = Descriptor(RazerEndpointType.Keyboard, LedMappings.Keyboard, "Emulator Keyboard");
        RazerDeviceDescriptor emulatorMouse = Descriptor(RazerEndpointType.Mouse, LedMappings.Mouse, "Emulator Mouse");

        await using RazerDeviceWatcher watcher = new(new StaticWatcher<RazerDeviceDescriptor>([keyboard]), [emulatorKeyboard, emulatorMouse]);
        ImmutableArray<RazerDeviceDescriptor> present = await GetFirstSnapshotAsync(watcher);

        CollectionAssert.AreEqual(new[] { keyboard, emulatorMouse }, present.ToArray());
    }

    [TestMethod]
    public async Task DefinedAndDetectedDevicesAreLoaded()
    {
        using FakeRzChromaSDK sdk = new();
        using TestHidDeviceList devices = new();
        devices.Add(new TestHidDevice(RazerDeviceDefinitions.VENDOR_ID, 0x010D));
        devices.Add(new TestHidDevice(RazerDeviceDefinitions.VENDOR_ID, 0x00FF));
        devices.Add(new TestHidDevice(0x1234, 0x00FF));
        await using RazerDeviceProvider provider = new(new RazerDeviceProviderOptions { LibrarySearchPaths = { sdk.Path }, Detection = HidDetectionModes.ProductId });

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        // The detected mouse is named by its product name
        CollectionAssert.AreEquivalent(new[] { ("BlackWidow Ultimate 2012", RazerEndpointType.Keyboard), ("Test", RazerEndpointType.Mouse) },
                                       provider.Devices.Select(x => (x.DeviceInfo.Model, ((RazerRGBDeviceInfo)x.DeviceInfo).EndpointType)).ToArray());
        CollectionAssert.AreEquivalent(new UsbId?[] { new UsbId(0x1532, 0x010D), new UsbId(0x1532, 0x00FF) }, provider.Devices.Select(x => x.DeviceInfo.UsbId).ToArray());
    }

    [TestMethod]
    public async Task EmulatorDevicesAreOnlyLoadedForEndpointsWithoutDevice()
    {
        await using RazerFixture fixture = new(RazerEndpointType.Keyboard | RazerEndpointType.Mouse);

        await fixture.Surface.AddProviderAsync(fixture.Provider);

        CollectionAssert.AreEquivalent(new[] { "BlackWidow Ultimate 2012", "Emulator Mouse" }, fixture.Provider.Devices.Select(x => x.DeviceInfo.Model).ToArray());

        // The mouse has its own effect
        IRGBDevice mouse = fixture.Provider.Devices.Single(x => x.DeviceInfo.Model == "Emulator Mouse");
        Assert.IsNull(mouse.DeviceInfo.UsbId);
        mouse.Submit([.. Enumerable.Repeat(ProviderFixture.COLOR, mouse.Leds.Count)]);
        fixture.Surface.Update();
        await fixture.WaitUntilAsync(() => fixture.HasReceived(mouse), "the colors are received");
    }

    [TestMethod]
    [DataRow(RazerEndpointType.Headset, LedId.Headset1, 1, 5, 10)]
    [DataRow(RazerEndpointType.Mousepad, LedId.Mousepad1, 1, 20, 10)]
    [DataRow(RazerEndpointType.Keypad, LedId.Keypad1, 4, 5, 19)]
    [DataRow(RazerEndpointType.ChromaLink, LedId.Custom1, 1, 5, 10)]
    public async Task AnEndpointWithoutMappingHasEveryLedOfItsGrid(RazerEndpointType endpoint, LedId first, int rows, int columns, int size)
    {
        await using RazerFixture fixture = new(endpoint);
        await fixture.Surface.AddProviderAsync(fixture.Provider);

        IRGBDevice device = fixture.Provider.Devices.Single(x => ((RazerRGBDeviceInfo)x.DeviceInfo).EndpointType == endpoint);
        CollectionAssert.AreEqual(Enumerable.Range(0, rows * columns).Select(x => (first + x, new Point((x % columns) * size, (x / columns) * size), new Size(size))).ToArray(),
                                  device.Leds.Select(x => (x.Id, x.Location, x.Size)).ToArray());

        // Every LED has its own key
        device.Submit([.. Enumerable.Repeat(ProviderFixture.COLOR, device.Leds.Count)]);
        fixture.Surface.Update();
        await fixture.WaitUntilAsync(() => fixture.HasReceived(device), "the colors are received");
    }

    [TestMethod]
    [DataRow(RazerEndpointType.Keyboard, 24, 19)]
    [DataRow(RazerEndpointType.Mouse, 7, 10)]
    public async Task AMappedEndpointHasTheMappedLedsAtTheirPlaceInTheGrid(RazerEndpointType endpoint, int columns, int size)
    {
        LedMapping<int> mapping = endpoint == RazerEndpointType.Keyboard ? LedMappings.Keyboard : LedMappings.Mouse;
        await using RazerFixture fixture = new(endpoint);
        await fixture.Surface.AddProviderAsync(fixture.Provider);

        IRGBDevice device = fixture.Provider.Devices.Single(x => ((RazerRGBDeviceInfo)x.DeviceInfo).EndpointType == endpoint);
        CollectionAssert.AreEqual(mapping.OrderBy(x => x.mapping).Select(x => (x.ledId, new Point((x.mapping % columns) * size, (x.mapping / columns) * size), new Size(size))).ToArray(),
                                  device.Leds.Select(x => (x.Id, x.Location, x.Size)).ToArray());
    }

    [TestMethod]
    public async Task AReplacedEffectIsDeleted()
    {
        await using RazerFixture fixture = new();
        await fixture.Surface.AddProviderAsync(fixture.Provider);
        IRGBDevice device = fixture.Provider.Devices.Single();

        device.Submit([.. Enumerable.Repeat(ProviderFixture.COLOR, device.Leds.Count)]);
        fixture.Surface.Update();
        await fixture.WaitUntilAsync(() => fixture.HasReceived(device), "the colors are received");

        device.Submit([.. Enumerable.Repeat(Color.FromRgb(0, 0, 255), device.Leds.Count)]);
        fixture.Surface.Update();
        await fixture.WaitUntilAsync(() => fixture.HasShown(device, 0x00FF0000), "the next colors are received");

        Assert.AreEqual(1, fixture.Sdk.EffectCount);
    }

    [TestMethod]
    public async Task ADevicePluggedInAgainHasOneEffect()
    {
        await using RazerFixture fixture = new();
        await fixture.Surface.AddProviderAsync(fixture.Provider);
        IRGBDevice device = fixture.Provider.Devices.Single();
        device.Submit([.. Enumerable.Repeat(ProviderFixture.COLOR, device.Leds.Count)]);
        fixture.Surface.Update();
        await fixture.WaitUntilAsync(() => fixture.HasReceived(device), "the colors are received");

        await fixture.UnplugAsync();
        await fixture.WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Disconnected, "the device is disconnected");
        fixture.ClearReceived();
        await fixture.PlugAsync();
        await fixture.WaitUntilAsync(() => fixture.HasReceived(device), "the colors are received again");
        await fixture.Provider.WaitForPendingWritesAsync();

        Assert.AreEqual(1, fixture.Sdk.EffectCount);
    }

    [TestMethod]
    public async Task ARestartOfSynapseIsNoticedWhileTheColorsDontChange()
    {
        await using RazerFixture fixture = new();
        await fixture.Surface.AddProviderAsync(fixture.Provider);
        IRGBDevice device = fixture.Provider.Devices.Single();
        device.Submit([.. Enumerable.Repeat(ProviderFixture.COLOR, device.Leds.Count)]);
        fixture.Surface.Update();
        await fixture.WaitUntilAsync(() => fixture.HasReceived(device), "the colors are received");

        // Only the heartbeat writes from here on, it finds the lost session and the colors are sent again in the new one
        fixture.Sdk.IsRunning = false;
        fixture.Sdk.IsRunning = true;
        fixture.ClearReceived();

        await fixture.WaitUntilAsync(() => fixture.HasReceived(device), "the colors are received again");
        await fixture.Provider.WaitForPendingWritesAsync();
        Assert.AreEqual(ProviderState.Ready, fixture.Provider.State);
        Assert.AreEqual(1, fixture.Sdk.EffectCount);
    }

    [TestMethod]
    [DataRow(RazerError.DllNotFound)]
    [DataRow(RazerError.DllInvalidSignature)]
    public async Task AKnownInitErrorFailsTheStart(RazerError error)
    {
        using FakeRzChromaSDK sdk = new() { InitResult = error };
        await using RazerDeviceProvider provider = new(Options(sdk));

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreNotEqual(ProviderState.Ready, result.State);
        Assert.IsFalse(sdk.IsInitialized);
    }

    [TestMethod]
    public async Task AnUnknownInitResultIsIgnoredAndLogged()
    {
        using FakeRzChromaSDK sdk = new() { InitResult = (RazerError)12345 };
        TestLogger logger = new();
        await using RazerDeviceProvider provider = new(Options(sdk), logger);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        Assert.AreEqual(1, logger.Count(21000));
    }

    [TestMethod]
    public void TheOptionsAreValid()
    {
        using RazerDeviceProvider provider = new();

        Assert.AreEqual("Razer", provider.Name);
        Assert.AreEqual(ProviderState.Stopped, provider.State);
    }

    [TestMethod]
    public void DefinitionsAreRequired()
        => Assert.ThrowsExactly<ArgumentException>(() => new RazerDeviceProvider(new RazerDeviceProviderOptions { DeviceDefinitions = null! }));

    [TestMethod]
    [DataRow(RazerEndpointType.None)]
    [DataRow(RazerEndpointType.All)]
    [DataRow(RazerEndpointType.Keyboard | RazerEndpointType.Mouse)]
    public void DefinitionsNeedExactlyOneEndpoint(RazerEndpointType endpoint)
    {
        RazerDeviceProviderOptions options = new()
        {
            DeviceDefinitions = RazerDeviceDefinitions.Default.With([new(RazerDeviceDefinitions.VENDOR_ID, 0xFFFF, RGBDeviceType.Mouse, "Broken", new RazerDeviceData(LedMappings.Mouse, endpoint))])
        };

        Assert.ThrowsExactly<ArgumentException>(() => new RazerDeviceProvider(options));
    }

    [TestMethod]
    public void ColorsAreSentAsBgr()
    {
        Assert.AreEqual(0x00332211u, RazerUpdateQueue.ToRazerColor(Color.FromRgb(0x11, 0x22, 0x33)));
        Assert.AreEqual(0x00FFFFFFu, RazerUpdateQueue.ToRazerColor(Color.FromRgb(0xFF, 0xFF, 0xFF)));
        Assert.AreEqual(0u, RazerUpdateQueue.ToRazerColor(Color.FromScRgb(0, 0, 0)));
    }

    [TestMethod]
    public void EveryEndpointHasAnEffectSize()
    {
        Dictionary<RazerEndpointType, int> expected = new()
        {
            [RazerEndpointType.Keyboard] = _Defines.KEYBOARD_MAX_LEDS,
            [RazerEndpointType.Mouse] = _Defines.MOUSE_MAX_LEDS,
            [RazerEndpointType.Headset] = _Defines.HEADSET_MAX_LEDS,
            [RazerEndpointType.Mousepad] = _Defines.MOUSEPAD_MAX_LEDS,
            [RazerEndpointType.Keypad] = _Defines.KEYPAD_MAX_LEDS,
            [RazerEndpointType.ChromaLink] = _Defines.CHROMALINK_MAX_LEDS
        };

        foreach ((RazerEndpointType endpoint, int ledCount) in expected)
            Assert.AreEqual(ledCount, RazerUpdateQueue.GetLedCount(endpoint));

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => RazerUpdateQueue.GetLedCount(RazerEndpointType.None));
    }

    #endregion
}
