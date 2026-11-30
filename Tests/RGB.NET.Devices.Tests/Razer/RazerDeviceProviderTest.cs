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
using RGB.NET.HID;

namespace RGB.NET.Devices.Tests.Razer;

[TestClass]
public class RazerDeviceProviderTest
{
    #region Helper

    private static RazerDeviceDescriptor Descriptor(RazerEndpointType endpoint, LedMapping<int> mapping, string model = "Test")
        => new("Razer", RGBDeviceType.Unknown, model, new RazerDeviceData(mapping, endpoint));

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
    public void DevicesOfAnEndpointShareTheirId()
    {
        Assert.AreEqual(Descriptor(RazerEndpointType.Keyboard, LedMappings.Keyboard, "A").Id, Descriptor(RazerEndpointType.Keyboard, LedMappings.Keyboard, "B").Id);
        Assert.AreEqual(Descriptor(RazerEndpointType.Keyboard, LedMappings.Keyboard).Id, Descriptor(RazerEndpointType.LaptopKeyboard, LedMappings.Keyboard).Id);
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
    public async Task DefinedAndDetectedDevicesAreFoundInTheDeviceList()
    {
        TestHidDeviceList devices = new();
        devices.Add(new TestHidDevice(RazerDeviceDefinitions.VENDOR_ID, 0x010D));
        devices.Add(new TestHidDevice(RazerDeviceDefinitions.VENDOR_ID, 0x00FF));
        devices.Add(new TestHidDevice(0x1234, 0x00FF));
        using RazerDeviceProvider provider = new(new RazerDeviceProviderOptions { Detection = HidDetectionModes.ProductId }, null, devices);

        await using IDeviceWatcher<RazerDeviceDescriptor> watcher = provider.CreateDeviceWatcher();
        ImmutableArray<RazerDeviceDescriptor> present = await GetFirstSnapshotAsync(watcher);

        Assert.HasCount(2, present);
        Assert.AreEqual("BlackWidow Ultimate 2012", present[0].Model);
        Assert.AreEqual(RazerEndpointType.Keyboard, present[0].Endpoint);
        Assert.AreEqual(RazerEndpointType.Mouse, present[1].Endpoint);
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
            [RazerEndpointType.LaptopKeyboard] = _Defines.KEYBOARD_MAX_LEDS,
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
