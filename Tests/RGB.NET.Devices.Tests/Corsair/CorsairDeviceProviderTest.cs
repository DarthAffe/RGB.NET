using System;
using System.Collections.Immutable;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.Corsair;
using RGB.NET.Devices.Corsair.Native;
using RGB.NET.Devices.Tests.Contract;

namespace RGB.NET.Devices.Tests.Corsair;

[TestClass]
public class CorsairDeviceProviderTest
{
    #region Helper

    private static ImmutableArray<CorsairLedPosition> Leds(CorsairLedGroup group, int count, int firstIndex = 1)
        => [.. Enumerable.Range(firstIndex, count).Select(i => new CorsairLedPosition(new CorsairLedId(group, i), i * 10, 5))];

    private static CorsairSdkDevice Device(CorsairDeviceType type, string model, ImmutableArray<CorsairLedPosition> leds, params CorsairChannel[] channels)
        => new("{TEST-ID}", "SERIAL1", model, type, leds.Length, leds, [.. channels]);

    private static CorsairChannel Channel(params (CorsairChannelDeviceType type, int ledCount)[] devices)
        => new(devices.Sum(x => x.ledCount), [.. devices.Select(x => new CorsairChannelDevice(x.type, x.ledCount))]);

    private static CorsairDeviceDescriptor[] Describe(CorsairSdkDevice device) => [.. CorsairDeviceDescriptor.Describe("Corsair", device)];

    #endregion

    #region Tests

    [TestMethod]
    public void TheSerialIsTheKey()
    {
        CorsairSdkDevice device = Device(CorsairDeviceType.Mouse, "M65", Leds(CorsairLedGroup.Mouse, 2));

        CorsairDeviceDescriptor descriptor = Describe(device).Single();

        Assert.AreEqual(new DeviceId("Corsair", "serial:SERIAL1"), descriptor.Id);
        Assert.AreEqual("{TEST-ID}", descriptor.SdkDeviceId);
        Assert.AreEqual(new DeviceId("Corsair", "id:{TEST-ID}"), Describe(device with { Serial = " " }).Single().Id);
        Assert.AreEqual(new DeviceId("Corsair", "id:{TEST-ID}"), Describe(device with { Serial = "S\u0001" }).Single().Id);
        Assert.AreEqual(new DeviceId("Corsair", "id:{ID}"), Describe(device with { Serial = "", Id = "{\u0001ID}" }).Single().Id);
    }

    [TestMethod]
    public void TheDeviceDescribesItsTypeAndModel()
    {
        CorsairDeviceDescriptor descriptor = Describe(Device(CorsairDeviceType.Mousemat, "MM800 DEMO", Leds(CorsairLedGroup.Mousemat, 15))).Single();

        Assert.AreEqual(RGBDeviceType.Mousepad, descriptor.DeviceType);
        Assert.AreEqual("Corsair", descriptor.Manufacturer);
        Assert.AreEqual("MM800", descriptor.Model);
        Assert.AreEqual(CorsairDeviceType.Mousemat, descriptor.CorsairDeviceType);
        Assert.IsNull(descriptor.ChannelDeviceType);
        Assert.AreEqual(15, descriptor.LedMapping.Count);
    }

    [TestMethod]
    [DataRow(CorsairDeviceType.Keyboard, RGBDeviceType.Keyboard)]
    [DataRow(CorsairDeviceType.MemoryModule, RGBDeviceType.DRAM)]
    [DataRow(CorsairDeviceType.Motherboard, RGBDeviceType.Mainboard)]
    [DataRow(CorsairDeviceType.Touchbar, RGBDeviceType.LedStripe)]
    [DataRow(CorsairDeviceType.LedController, RGBDeviceType.Unknown)]
    [DataRow((CorsairDeviceType)0x8000, RGBDeviceType.Unknown)]
    public void DeviceTypesAreMapped(CorsairDeviceType type, RGBDeviceType expected)
        => Assert.AreEqual(expected, CorsairDeviceDescriptor.GetDeviceType(type));

    [TestMethod]
    public void ChannelDevicesAreSeparateDevices()
    {
        CorsairSdkDevice controller = Device(CorsairDeviceType.FanLedController, "Commander PRO", Leds(CorsairLedGroup.Keyboard, 0),
                                             Channel((CorsairChannelDeviceType.FanHD, 12), (CorsairChannelDeviceType.FanLL, 16)),
                                             Channel((CorsairChannelDeviceType.Strip, 10)));
        controller = controller with { LedCount = 38, Leds = Leds(CorsairLedGroup.DIY_Channel1, 38) };

        CorsairDeviceDescriptor[] descriptors = Describe(controller);

        CollectionAssert.AreEqual(new[] { "serial:SERIAL1/ch0/0", "serial:SERIAL1/ch0/1", "serial:SERIAL1/ch1/0" }, descriptors.Select(x => x.Id.HardwareKey).ToArray());
        CollectionAssert.AreEqual(new[] { "HD Fan", "LL Fan", "LED Strip" }, descriptors.Select(x => x.Model).ToArray());
        CollectionAssert.AreEqual(new[] { RGBDeviceType.Fan, RGBDeviceType.Fan, RGBDeviceType.LedStripe }, descriptors.Select(x => x.DeviceType).ToArray());
        CollectionAssert.AreEqual(new[] { 0, 12, 28 }, descriptors.Select(x => x.LedOffset).ToArray());
        CollectionAssert.AreEqual(new[] { 12, 16, 10 }, descriptors.Select(x => x.Leds.Length).ToArray());

        // Every device gets its own leds of the controller
        Assert.AreEqual(new CorsairLedId(CorsairLedGroup.DIY_Channel1, 13), descriptors[1].Leds[0].Id);
        Assert.AreEqual(new CorsairLedId(CorsairLedGroup.DIY_Channel1, 29), descriptors[2].Leds[0].Id);
        Assert.IsTrue(descriptors.All(x => x.SdkDeviceId == "{TEST-ID}"));
        Assert.AreEqual(CorsairChannelDeviceType.FanLL, descriptors[1].ChannelDeviceType);
    }

    [TestMethod]
    public void TheLedsOfTheControllerComeFirst()
    {
        CorsairSdkDevice cooler = Device(CorsairDeviceType.Cooler, "H150i", Leds(CorsairLedGroup.DIY_Channel1, 20), Channel((CorsairChannelDeviceType.FanQL, 8)));

        CorsairDeviceDescriptor[] descriptors = Describe(cooler);

        Assert.HasCount(2, descriptors);
        Assert.AreEqual(("serial:SERIAL1", RGBDeviceType.Cooler, 12, 0), (descriptors[0].Id.HardwareKey, descriptors[0].DeviceType, descriptors[0].Leds.Length, descriptors[0].LedOffset));
        Assert.AreEqual(("serial:SERIAL1/ch0/0", RGBDeviceType.Fan, 8, 12), (descriptors[1].Id.HardwareKey, descriptors[1].DeviceType, descriptors[1].Leds.Length, descriptors[1].LedOffset));
    }

    [TestMethod]
    public void EmptyChannelsAreSkipped()
    {
        CorsairSdkDevice controller = Device(CorsairDeviceType.FanLedController, "Commander CORE", Leds(CorsairLedGroup.DIY_Channel1, 8),
                                             new CorsairChannel(0, []),
                                             Channel((CorsairChannelDeviceType.FanSP, 8)));

        CorsairDeviceDescriptor descriptor = Describe(controller).Single();

        Assert.AreEqual("serial:SERIAL1/ch1/0", descriptor.Id.HardwareKey);
        Assert.AreEqual(0, descriptor.LedOffset);
    }

    [TestMethod]
    public void AChannelStartsBehindAllLedsOfTheChannelsBeforeIt()
    {
        // The SDK does not list the devices of the first channel and only one of the second
        CorsairSdkDevice controller = Device(CorsairDeviceType.FanLedController, "Commander CORE", Leds(CorsairLedGroup.DIY_Channel1, 42),
                                             new CorsairChannel(10, []),
                                             new CorsairChannel(20, [new CorsairChannelDevice(CorsairChannelDeviceType.FanSP, 8)]),
                                             Channel((CorsairChannelDeviceType.Strip, 5), (CorsairChannelDeviceType.Strip, 5)));

        CorsairDeviceDescriptor[] descriptors = Describe(controller);

        CollectionAssert.AreEqual(new[] { ("serial:SERIAL1", 0, 2), ("serial:SERIAL1/ch1/0", 12, 8), ("serial:SERIAL1/ch2/0", 32, 5), ("serial:SERIAL1/ch2/1", 37, 5) },
                                  descriptors.Select(x => (x.Id.HardwareKey, x.LedOffset, x.Leds.Length)).ToArray());
        Assert.AreEqual(new CorsairLedId(CorsairLedGroup.DIY_Channel1, 33), descriptors[2].LedMapping[LedId.LedStripe1]);
    }

    [TestMethod]
    public void MissingLedsDontBreakTheDescription()
    {
        // The SDK reports more leds than it has positions for
        CorsairSdkDevice controller = Device(CorsairDeviceType.FanLedController, "Commander PRO", Leds(CorsairLedGroup.DIY_Channel1, 10),
                                             Channel((CorsairChannelDeviceType.FanHD, 8), (CorsairChannelDeviceType.FanHD, 8)));
        controller = controller with { LedCount = 16 };

        CorsairDeviceDescriptor[] descriptors = Describe(controller);

        CollectionAssert.AreEqual(new[] { 8, 2 }, descriptors.Select(x => x.Leds.Length).ToArray());
    }

    [TestMethod]
    [DataRow("iCUE LINK System Hub", CorsairChannelDeviceType.EightLedSeriesFan, 8, RGBDeviceType.Fan, "RX Fan")]
    [DataRow("Commander PRO", CorsairChannelDeviceType.EightLedSeriesFan, 8, RGBDeviceType.Fan, "8-Led-Series Fan")]
    [DataRow("iCUE LINK System Hub", CorsairChannelDeviceType.Invalid, 18, RGBDeviceType.Fan, "LX Fan")]
    [DataRow("iCUE LINK System Hub", CorsairChannelDeviceType.Invalid, 12, RGBDeviceType.Unknown, "Unknown Device")]
    [DataRow("Commander PRO", (CorsairChannelDeviceType)99, 4, RGBDeviceType.Unknown, "Unknown Device")]
    [DataRow("Commander PRO", CorsairChannelDeviceType.Pump, 16, RGBDeviceType.Cooler, "Pump")]
    [DataRow("Commander PRO", CorsairChannelDeviceType.DRAM, 10, RGBDeviceType.DRAM, "DRAM")]
    [DataRow("LS100 Starter Kit", CorsairChannelDeviceType.Strip, 138, RGBDeviceType.LedStripe, "LS100 LED Strip (dual monitor)")]
    [DataRow("LS100 Starter Kit", CorsairChannelDeviceType.Strip, 84, RGBDeviceType.LedStripe, "LS100 LED Strip (single monitor)")]
    [DataRow("LS100 Starter Kit", CorsairChannelDeviceType.Strip, 15, RGBDeviceType.LedStripe, "LS100 LED Strip (short)")]
    [DataRow("LS100 Starter Kit", CorsairChannelDeviceType.Strip, 27, RGBDeviceType.LedStripe, "LS100 LED Strip (long)")]
    [DataRow("LS100 Starter Kit", CorsairChannelDeviceType.Strip, 20, RGBDeviceType.LedStripe, "LED Strip")]
    public void ChannelDevicesAreNamedLikeIniCUE(string controllerModel, CorsairChannelDeviceType type, int ledCount, RGBDeviceType expectedType, string expectedModel)
        => Assert.AreEqual((expectedType, expectedModel), CorsairDeviceDescriptor.GetChannelDevice(controllerModel, type, ledCount));

    [TestMethod]
    public void LedsAreNumberedInTheOrderOfTheirIds()
    {
        CorsairLedId first = new(CorsairLedGroup.DIY_Channel1, 1);
        CorsairLedId second = new(CorsairLedGroup.DIY_Channel1, 2);

        LedMapping<CorsairLedId> mapping = LedMappings.Create(RGBDeviceType.Fan, [second, first, second]);

        Assert.IsTrue(mapping.IsFrozen);
        Assert.AreEqual(2, mapping.Count);
        Assert.AreEqual(first, mapping[LedId.Fan1]);
        Assert.AreEqual(second, mapping[LedId.Fan2]);
        Assert.AreEqual(LedId.Unknown1, LedMappings.Create((RGBDeviceType)0x40000000, [first]).LedIds.Single());
    }

    [TestMethod]
    public void KeyboardsOnlyGetTheirKeys()
    {
        CorsairLedId escape = new(CorsairLedGroup.Keyboard, CorsairLedIdKeyboard.Escape);
        CorsairLedId unknownKey = new(CorsairLedGroup.Keyboard, 0x0FFF);
        CorsairLedId gKey = new(CorsairLedGroup.KeyboardGKeys, 1);
        CorsairLedId edge1 = new(CorsairLedGroup.KeyboardEdge, 1);
        CorsairLedId edge2 = new(CorsairLedGroup.KeyboardEdge, 2);
        CorsairLedId oem = new(CorsairLedGroup.KeyboardOem, 1);

        LedMapping<CorsairLedId> mapping = LedMappings.Create(RGBDeviceType.Keyboard, [edge2, escape, unknownKey, gKey, edge1, oem]);

        Assert.AreEqual(6, mapping.Count);
        Assert.AreEqual(escape, mapping[LedId.Keyboard_Escape]);
        Assert.AreEqual(unknownKey, mapping[LedId.Unknown1]);
        Assert.AreEqual(gKey, mapping[LedId.Keyboard_Programmable1]);
        Assert.AreEqual(edge1, mapping[LedId.LedStripe1]);
        Assert.AreEqual(edge2, mapping[LedId.LedStripe2]);
        Assert.AreEqual(oem, mapping[LedId.Keyboard_Custom1]);
        Assert.IsFalse(mapping.Contains(LedId.Invalid));
        Assert.IsFalse(mapping.Contains(LedId.Keyboard_F1));
    }

    [TestMethod]
    public void AnotherLedSetOrOtherSdkIdsHaveAnotherSignature()
    {
        CorsairDeviceDescriptor fan8 = Describe(Device(CorsairDeviceType.Cooler, "Fan", Leds(CorsairLedGroup.DIY_Channel1, 8))).Single();
        CorsairDeviceDescriptor fan8Again = Describe(Device(CorsairDeviceType.Cooler, "Fan", Leds(CorsairLedGroup.DIY_Channel1, 8))).Single();
        CorsairDeviceDescriptor fan8OnOtherIds = Describe(Device(CorsairDeviceType.Cooler, "Fan", Leds(CorsairLedGroup.DIY_Channel1, 8, 20))).Single();
        CorsairDeviceDescriptor fan12 = Describe(Device(CorsairDeviceType.Cooler, "Fan", Leds(CorsairLedGroup.DIY_Channel1, 12))).Single();

        Assert.IsNotNull(fan8.LedSignature);
        Assert.AreEqual(fan8.LedSignature, fan8Again.LedSignature);
        Assert.AreNotEqual(fan8.LedSignature, fan12.LedSignature);

        // The same LEDs, written with other SDK ids
        CollectionAssert.AreEquivalent(fan8.LedMapping.LedIds.ToArray(), fan8OnOtherIds.LedMapping.LedIds.ToArray());
        Assert.AreNotEqual(fan8.LedSignature, fan8OnOtherIds.LedSignature);
    }

    [TestMethod]
    [DataRow(CorsairPhysicalKeyboardLayout.US, KeyboardLayoutType.ANSI)]
    [DataRow(CorsairPhysicalKeyboardLayout.UK, KeyboardLayoutType.ISO)]
    [DataRow(CorsairPhysicalKeyboardLayout.BR, KeyboardLayoutType.ABNT)]
    [DataRow(CorsairPhysicalKeyboardLayout.JP, KeyboardLayoutType.JIS)]
    [DataRow(CorsairPhysicalKeyboardLayout.KR, KeyboardLayoutType.KS)]
    [DataRow(CorsairPhysicalKeyboardLayout.Invalid, KeyboardLayoutType.Unknown)]
    public void KeyboardLayoutsAreMapped(CorsairPhysicalKeyboardLayout layout, KeyboardLayoutType expected)
        => Assert.AreEqual(expected, CorsairKeyboardRGBDeviceInfo.GetLayoutType(layout));

    [TestMethod]
    [DataRow(CorsairLogicalKeyboardLayout.US_Int, "US")]
    [DataRow(CorsairLogicalKeyboardLayout.DE, "DE")]
    [DataRow(CorsairLogicalKeyboardLayout.MEX, "MEX")]
    [DataRow(CorsairLogicalKeyboardLayout.Invalid, null)]
    [DataRow((CorsairLogicalKeyboardLayout)19, null)]
    public void LogicalLayoutsAreMapped(CorsairLogicalKeyboardLayout layout, string expected)
        => Assert.AreEqual(expected, CorsairKeyboardRGBDeviceInfo.GetLogicalLayoutName(layout));

    [TestMethod]
    public void EveryLogicalLayoutHasItsName()
    {
        foreach (CorsairLogicalKeyboardLayout layout in Enum.GetValues<CorsairLogicalKeyboardLayout>())
        {
            if (layout == CorsairLogicalKeyboardLayout.Invalid) continue;

            string expected = (layout == CorsairLogicalKeyboardLayout.US_Int) ? "US" : layout.ToString();
            Assert.AreEqual(expected, CorsairKeyboardRGBDeviceInfo.GetLogicalLayoutName(layout), layout.ToString());
        }
    }

    [TestMethod]
    public void TheKeyboardKeepsItsLayout()
    {
        CorsairSdkDevice keyboard = Device(CorsairDeviceType.Keyboard, "K70", Leds(CorsairLedGroup.Keyboard, 3))
                                    with { PhysicalLayout = CorsairPhysicalKeyboardLayout.UK, LogicalLayout = CorsairLogicalKeyboardLayout.DE };

        CorsairKeyboardRGBDeviceInfo info = new(Describe(keyboard).Single(), "Corsair K70");

        Assert.AreEqual(KeyboardLayoutType.ISO, info.Layout);
        Assert.AreEqual(CorsairLogicalKeyboardLayout.DE, info.CorsairLogicalLayout);
        Assert.AreEqual("DE", info.LogicalLayout);
        Assert.AreEqual("{TEST-ID}", info.DeviceId);
        Assert.AreEqual(3, info.LedCount);
    }

    [TestMethod]
    public void DeviceIdsAreNullTerminatedUtf8()
    {
        _CorsairString id = _CorsairString.From("{1234-ä}");

        Assert.AreEqual("{1234-ä}", id.ToString());
        Assert.AreEqual(0, ((ReadOnlySpan<byte>)id)[9]);
        Assert.AreEqual(string.Empty, default(_CorsairString).ToString());
        Assert.ThrowsExactly<ArgumentException>(() => _CorsairString.From(new string('x', _CUESDK.CORSAIR_STRING_SIZE_M)));
        Assert.AreEqual(new string('x', _CUESDK.CORSAIR_STRING_SIZE_M - 1), _CorsairString.From(new string('x', _CUESDK.CORSAIR_STRING_SIZE_M - 1)).ToString());
    }

    [TestMethod]
    public void TheNativeStructsHaveTheSizesOfTheSDK()
    {
        Assert.AreEqual(396, Unsafe.SizeOf<_CorsairDeviceInfo>());
        Assert.AreEqual(24, Unsafe.SizeOf<_CorsairLedPosition>());
        Assert.AreEqual(8, Unsafe.SizeOf<_CorsairLedColor>());
        Assert.AreEqual(40, Unsafe.SizeOf<_CorsairSessionStateChanged>());

        // The union of 8-byte values and pointers follows the type, aligned to 8
        Assert.AreEqual(24, Unsafe.SizeOf<_CorsairProperty>());
        Assert.AreEqual(16, Unsafe.SizeOf<_CorsairEvent>());
    }

    [TestMethod]
    public void TheOptionsAreValid()
    {
        using CorsairDeviceProvider provider = new();

        Assert.AreEqual("Corsair", provider.Name);
        Assert.AreEqual(ProviderState.Stopped, provider.State);
        Assert.IsTrue(provider.SupportsControlHandoff);
        Assert.IsNull(provider.SessionDetails);
    }

    [TestMethod]
    public async Task ThePropertiesOfTheSdkAreFreed()
    {
        await using CorsairFixture fixture = new();

        await fixture.Surface.AddProviderAsync(fixture.Provider);

        Assert.HasCount(1, fixture.Provider.Devices);
        Assert.AreEqual(0, fixture.Sdk.OpenProperties);
    }

    [TestMethod]
    public async Task TheControlIsHandedToiCUEAndTakenBack()
    {
        await using CorsairFixture fixture = new();
        await fixture.Surface.AddProviderAsync(fixture.Provider);
        Assert.IsTrue(fixture.Sdk.IsControlled(CorsairFixture.DEVICE_ID));

        await fixture.Provider.ReleaseControlAsync();
        Assert.IsFalse(fixture.Sdk.IsControlled(CorsairFixture.DEVICE_ID));

        await fixture.Provider.ResumeControlAsync();
        Assert.IsTrue(fixture.Sdk.IsControlled(CorsairFixture.DEVICE_ID));
    }

    [TestMethod]
    public async Task TheFirstChannelDeviceOfAControllerWithoutLedsStartsAtTheTopLeft()
    {
        // The Commander PRO has no LEDs of its own, so its strip starts at led offset 0
        await using CorsairFixture fixture = new();
        await fixture.Surface.AddProviderAsync(fixture.Provider);

        IRGBDevice strip = fixture.Provider.Devices.Single();
        Assert.AreEqual(new Point(0, 0), strip.Leds.First().Location);
        Assert.AreEqual(new Point(10, 0), strip.Leds.Skip(1).First().Location);
    }

    [TestMethod]
    public async Task AReleaseEndsWithTheStop()
    {
        await using CorsairFixture fixture = new();
        await fixture.Surface.AddProviderAsync(fixture.Provider);
        await fixture.Provider.ReleaseControlAsync();

        await fixture.Provider.StopAsync();
        Assert.AreEqual(ProviderState.Ready, (await fixture.Provider.StartAsync()).State);

        Assert.IsTrue(fixture.Sdk.IsControlled(CorsairFixture.DEVICE_ID));
    }

    [TestMethod]
    public async Task ADeviceWhoseControlWasTakenGetsItBack()
    {
        await using CorsairFixture fixture = new();
        await fixture.Surface.AddProviderAsync(fixture.Provider);
        IRGBDevice device = fixture.Provider.Devices.Single();
        int requests = fixture.Sdk.ControlRequests;

        fixture.Sdk.TakeControl(CorsairFixture.DEVICE_ID);
        device.Submit([.. Enumerable.Repeat(ProviderFixture.COLOR, device.Leds.Count)]);
        fixture.Surface.Update();

        // The failed writes disconnect the device, it asks for the control again when it is rebound
        await fixture.WaitUntilAsync(() => fixture.HasReceived(device), "the colors are received");
        Assert.AreEqual(requests + 1, fixture.Sdk.ControlRequests);
        Assert.AreSame(device, fixture.Provider.Devices.Single());
    }

    [TestMethod]
    public async Task ADeviceControlledByAnotherClientIsKept()
    {
        await using CorsairFixture fixture = new();
        await fixture.Surface.AddProviderAsync(fixture.Provider);
        IRGBDevice device = fixture.Provider.Devices.Single();
        int requests = fixture.Sdk.ControlRequests;

        fixture.Sdk.RefusesControl = true;
        fixture.Sdk.TakeControl(CorsairFixture.DEVICE_ID);
        device.Submit([.. Enumerable.Repeat(ProviderFixture.COLOR, device.Leds.Count)]);
        fixture.Surface.Update();

        await fixture.WaitUntilAsync(() => fixture.Sdk.ControlRequests >= (requests + 3), "the control is requested again");
        Assert.AreSame(device, fixture.Provider.Devices.Single());
        Assert.AreEqual(DeviceConnectionState.Disconnected, device.ConnectionState);

        fixture.Sdk.RefusesControl = false;
        await fixture.WaitUntilAsync(() => fixture.HasReceived(device), "the colors are received");
        Assert.AreSame(device, fixture.Provider.Devices.Single());
    }

    [TestMethod]
    public void TheConnectionTimeoutNeedsToBePositive()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new CorsairDeviceProvider(new CorsairDeviceProviderOptions { ConnectionTimeout = TimeSpan.Zero }));
        using CorsairDeviceProvider provider = new(new CorsairDeviceProviderOptions { ConnectionTimeout = System.Threading.Timeout.InfiniteTimeSpan });
    }

    #endregion
}
