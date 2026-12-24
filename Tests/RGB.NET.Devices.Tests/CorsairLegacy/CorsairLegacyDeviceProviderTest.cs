using System;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.CorsairLegacy;
using RGB.NET.Devices.CorsairLegacy.Native;
using RGB.NET.Devices.Tests.Contract;

namespace RGB.NET.Devices.Tests.CorsairLegacy;

[TestClass]
public class CorsairLegacyDeviceProviderTest
{
    #region Helper

    private static ImmutableArray<CorsairLedPosition> Leds(CorsairLedId first, int count)
        => [.. Enumerable.Range(0, count).Select(i => new CorsairLedPosition(first + i, new Rectangle(i * 10, 5, 10, 10)))];

    private static CorsairSdkDevice Device(CorsairDeviceType type, string model, ImmutableArray<CorsairLedPosition> leds, params CorsairChannel[] channels)
        => new(3, "{TEST-ID}", model, type, leds.Length, leds, [.. channels]);

    private static CorsairChannel Channel(params (CorsairChannelDeviceType type, int ledCount)[] devices)
        => new(devices.Sum(x => x.ledCount), [.. devices.Select(x => new CorsairChannelDevice(x.type, x.ledCount))]);

    private static CorsairDeviceDescriptor[] Describe(params CorsairSdkDevice[] devices) => [.. CorsairDeviceDescriptor.Describe("CorsairLegacy", devices)];

    #endregion

    #region Tests

    [TestMethod]
    public void TheSdkIdIsTheKey()
    {
        CorsairDeviceDescriptor descriptor = Describe(Device(CorsairDeviceType.Mouse, "M65", Leds(CorsairLedId.B1, 2))).Single();

        Assert.AreEqual(new DeviceId("CorsairLegacy", "id:{TEST-ID}"), descriptor.Id);
        Assert.AreEqual("{TEST-ID}", descriptor.SdkDeviceId);
        Assert.AreEqual(3, descriptor.CorsairDeviceIndex);
    }

    [TestMethod]
    public void DevicesWithoutIdAreToldApartByTheirOrder()
    {
        CorsairSdkDevice mouse = Device(CorsairDeviceType.Mouse, "M65", Leds(CorsairLedId.B1, 2)) with { Id = "" };
        CorsairSdkDevice keyboard = Device(CorsairDeviceType.Keyboard, "K70", Leds(CorsairLedId.Escape, 2)) with { Id = " " };

        CorsairDeviceDescriptor[] descriptors = Describe(mouse, keyboard, mouse with { Model = "M65 DEMO" }, Device(CorsairDeviceType.Mouse, "M65", Leds(CorsairLedId.B1, 2)));

        CollectionAssert.AreEqual(new[] { "model:M65/0", "model:K70/0", "model:M65/1", "id:{TEST-ID}" }, descriptors.Select(x => x.Id.HardwareKey).ToArray());
    }

    [TestMethod]
    public void ControlCharactersAreNoPartOfTheKey()
    {
        CorsairSdkDevice mouse = Device(CorsairDeviceType.Mouse, "M65", Leds(CorsairLedId.B1, 2)) with { Id = "{ID\u0001}" };

        CollectionAssert.AreEqual(new[] { "model:M65/0", "model:M65/1" }, Describe(mouse, mouse with { Model = "M\u007F65" }).Select(x => x.Id.HardwareKey).ToArray());
    }

    [TestMethod]
    public void TheDeviceDescribesItsTypeAndModel()
    {
        CorsairDeviceDescriptor descriptor = Describe(Device(CorsairDeviceType.Mousepad, "MM800 DEMO", Leds(CorsairLedId.Zone1, 15))).Single();

        Assert.AreEqual(RGBDeviceType.Mousepad, descriptor.DeviceType);
        Assert.AreEqual("Corsair", descriptor.Manufacturer);
        Assert.AreEqual("MM800", descriptor.Model);
        Assert.AreEqual(CorsairDeviceType.Mousepad, descriptor.CorsairDeviceType);
        Assert.IsNull(descriptor.ChannelDeviceType);
        Assert.AreEqual(15, descriptor.LedMapping.Count);
        Assert.AreEqual(CorsairLedId.Zone15, descriptor.LedMapping[LedId.Mousepad15]);
    }

    [TestMethod]
    [DataRow(CorsairDeviceType.Keyboard, RGBDeviceType.Keyboard)]
    [DataRow(CorsairDeviceType.MemoryModule, RGBDeviceType.DRAM)]
    [DataRow(CorsairDeviceType.Touchbar, RGBDeviceType.Keypad)]
    [DataRow(CorsairDeviceType.CommanderPro, RGBDeviceType.LedController)]
    [DataRow(CorsairDeviceType.LightningNodePro, RGBDeviceType.LedController)]
    [DataRow(CorsairDeviceType.Cooler, RGBDeviceType.Cooler)]
    [DataRow(CorsairDeviceType.Unknown, RGBDeviceType.Unknown)]
    [DataRow((CorsairDeviceType)99, RGBDeviceType.Unknown)]
    public void DeviceTypesAreMapped(CorsairDeviceType type, RGBDeviceType expected)
        => Assert.AreEqual(expected, CorsairDeviceDescriptor.GetDeviceType(type));

    [TestMethod]
    public void ChannelDevicesAreSeparateDevices()
    {
        CorsairSdkDevice controller = Device(CorsairDeviceType.CommanderPro, "Commander PRO", Leds(CorsairLedId.CustomDeviceChannel1Led1, 38),
                                             Channel((CorsairChannelDeviceType.FanHD, 12), (CorsairChannelDeviceType.FanLL, 16)),
                                             Channel((CorsairChannelDeviceType.Strip, 10)));

        CorsairDeviceDescriptor[] descriptors = Describe(controller);

        CollectionAssert.AreEqual(new[] { "id:{TEST-ID}/ch0/0", "id:{TEST-ID}/ch0/1", "id:{TEST-ID}/ch1/0" }, descriptors.Select(x => x.Id.HardwareKey).ToArray());
        CollectionAssert.AreEqual(new[] { "HD Fan", "LL Fan", "LED Strip" }, descriptors.Select(x => x.Model).ToArray());
        CollectionAssert.AreEqual(new[] { RGBDeviceType.Fan, RGBDeviceType.Fan, RGBDeviceType.LedStripe }, descriptors.Select(x => x.DeviceType).ToArray());
        CollectionAssert.AreEqual(new[] { 0, 12, 28 }, descriptors.Select(x => x.LedOffset).ToArray());
        CollectionAssert.AreEqual(new[] { 12, 16, 10 }, descriptors.Select(x => x.Leds.Length).ToArray());

        // Every device gets its own leds of the controller, numbered from 1
        Assert.AreEqual(CorsairLedId.CustomDeviceChannel1Led1 + 12, descriptors[1].LedMapping[LedId.Fan1]);
        Assert.AreEqual(CorsairLedId.CustomDeviceChannel1Led1 + 28, descriptors[2].LedMapping[LedId.LedStripe1]);
        Assert.IsTrue(descriptors.All(x => (x.SdkDeviceId == "{TEST-ID}") && (x.CorsairDeviceIndex == 3) && (x.CorsairDeviceType == CorsairDeviceType.CommanderPro)));
        Assert.AreEqual(CorsairChannelDeviceType.FanLL, descriptors[1].ChannelDeviceType);
    }

    [TestMethod]
    public void TheLedsOfTheControllerComeFirst()
    {
        CorsairSdkDevice cooler = Device(CorsairDeviceType.Cooler, "H150i", Leds(CorsairLedId.CustomDeviceChannel1Led1, 20), Channel((CorsairChannelDeviceType.FanQL, 8)));

        CorsairDeviceDescriptor[] descriptors = Describe(cooler);

        Assert.HasCount(2, descriptors);
        Assert.AreEqual(("id:{TEST-ID}", RGBDeviceType.Cooler, 12, 0), (descriptors[0].Id.HardwareKey, descriptors[0].DeviceType, descriptors[0].Leds.Length, descriptors[0].LedOffset));
        Assert.AreEqual(("id:{TEST-ID}/ch0/0", RGBDeviceType.Fan, 8, 12), (descriptors[1].Id.HardwareKey, descriptors[1].DeviceType, descriptors[1].Leds.Length, descriptors[1].LedOffset));
        Assert.AreEqual(LedId.Cooler12, descriptors[0].LedMapping.LedIds.Max());
    }

    [TestMethod]
    public void AChannelStartsBehindAllLedsOfTheChannelsBeforeIt()
    {
        // The SDK does not list the devices of the first channel and only one of the second
        CorsairSdkDevice controller = Device(CorsairDeviceType.CommanderPro, "Commander PRO", Leds(CorsairLedId.CustomDeviceChannel1Led1, 42),
                                             new CorsairChannel(10, []),
                                             new CorsairChannel(20, [new CorsairChannelDevice(CorsairChannelDeviceType.FanSP, 8)]),
                                             Channel((CorsairChannelDeviceType.Strip, 5), (CorsairChannelDeviceType.Strip, 5)));

        CorsairDeviceDescriptor[] descriptors = Describe(controller);

        CollectionAssert.AreEqual(new[] { ("id:{TEST-ID}", 0, 2), ("id:{TEST-ID}/ch1/0", 12, 8), ("id:{TEST-ID}/ch2/0", 32, 5), ("id:{TEST-ID}/ch2/1", 37, 5) },
                                  descriptors.Select(x => (x.Id.HardwareKey, x.LedOffset, x.Leds.Length)).ToArray());
        Assert.AreEqual(CorsairLedId.CustomDeviceChannel1Led1 + 32, descriptors[2].LedMapping[LedId.LedStripe1]);
    }

    [TestMethod]
    public void OnlyDIYDevicesAreSplit()
    {
        CorsairSdkDevice keyboard = Device(CorsairDeviceType.Keyboard, "K95", Leds(CorsairLedId.Escape, 4), Channel((CorsairChannelDeviceType.Strip, 2)));

        CorsairDeviceDescriptor descriptor = Describe(keyboard).Single();

        Assert.AreEqual("id:{TEST-ID}", descriptor.Id.HardwareKey);
        Assert.AreEqual(4, descriptor.Leds.Length);
    }

    [TestMethod]
    public void ChannelDevicesWithoutLedsAreSkipped()
    {
        // The SDK reports more channel devices than LEDs
        CorsairSdkDevice controller = Device(CorsairDeviceType.LightningNodePro, "Lightning Node PRO", Leds(CorsairLedId.CustomDeviceChannel1Led1, 10),
                                             Channel((CorsairChannelDeviceType.Strip, 8), (CorsairChannelDeviceType.Strip, 8), (CorsairChannelDeviceType.Strip, 8)));
        controller = controller with { LedCount = 16 };

        CorsairDeviceDescriptor[] descriptors = Describe(controller);

        CollectionAssert.AreEqual(new[] { 8, 2 }, descriptors.Select(x => x.Leds.Length).ToArray());
    }

    [TestMethod]
    [DataRow(CorsairChannelDeviceType.FanSP, 4, RGBDeviceType.Fan, "SP Fan")]
    [DataRow(CorsairChannelDeviceType.FanML, 4, RGBDeviceType.Fan, "ML Fan")]
    [DataRow(CorsairChannelDeviceType.EightLedSeriesFan, 8, RGBDeviceType.Fan, "8-Led-Series Fan")]
    [DataRow(CorsairChannelDeviceType.DAP, 4, RGBDeviceType.Fan, "DAP Fan")]
    [DataRow(CorsairChannelDeviceType.Pump, 16, RGBDeviceType.Cooler, "Pump")]
    [DataRow(CorsairChannelDeviceType.WaterBlock, 16, RGBDeviceType.Cooler, "Water Block")]
    [DataRow(CorsairChannelDeviceType.Strip, 10, RGBDeviceType.LedStripe, "LED Strip")]
    [DataRow(CorsairChannelDeviceType.Invalid, 4, RGBDeviceType.Unknown, "Commander PRO")]
    [DataRow((CorsairChannelDeviceType)99, 4, RGBDeviceType.Unknown, "Commander PRO")]
    public void ChannelDevicesAreNamedLikeInCUE(CorsairChannelDeviceType type, int ledCount, RGBDeviceType expectedType, string expectedModel)
        => Assert.AreEqual((expectedType, expectedModel), CorsairDeviceDescriptor.GetChannelDevice("Commander PRO", type, ledCount));

    [TestMethod]
    [DataRow(138, "LS100 LED Strip (dual monitor)")]
    [DataRow(84, "LS100 LED Strip (single monitor)")]
    [DataRow(15, "LS100 LED Strip (short)")]
    [DataRow(27, "LS100 LED Strip (long)")]
    [DataRow(20, "LED Strip")]
    public void LS100StripsAreNamedByTheirLength(int ledCount, string expectedModel)
        => Assert.AreEqual((RGBDeviceType.LedStripe, expectedModel), CorsairDeviceDescriptor.GetChannelDevice("LS100 Starter Kit", CorsairChannelDeviceType.Strip, ledCount));

    [TestMethod]
    public void KeyboardsOnlyGetTheKeysOfTheirTable()
    {
        LedMapping<CorsairLedId> mapping = LedMappings.Create(CorsairDeviceType.Keyboard, RGBDeviceType.Keyboard,
                                                              [CorsairLedId.Escape, CorsairLedId.Invalid, CorsairLedId.OemLed1, CorsairLedId.OemLed101, CorsairLedId.Lightbar1, CorsairLedId.B20, CorsairLedId.Escape]);

        Assert.IsTrue(mapping.IsFrozen);
        Assert.AreEqual(4, mapping.Count);
        Assert.AreEqual(CorsairLedId.Escape, mapping[LedId.Keyboard_Escape]);
        Assert.AreEqual(CorsairLedId.OemLed1, mapping[LedId.Custom1]);
        Assert.AreEqual(CorsairLedId.OemLed101, mapping[LedId.Custom101]);
        Assert.AreEqual(CorsairLedId.Lightbar1, mapping[LedId.LedStripe1]);
        Assert.IsFalse(mapping.Contains(CorsairLedId.B20));
    }

    [TestMethod]
    public void TheTablesAreFrozen()
    {
        Assert.IsTrue(LedMappings.Keyboard.IsFrozen);
        Assert.IsFalse(LedMappings.Keyboard.Contains(LedId.Invalid));
        Assert.AreEqual(CorsairLedId.OemLed250, LedMappings.Keyboard[LedId.Custom250]);
        Assert.AreEqual(CorsairLedId.Lightbar50, LedMappings.Keyboard[LedId.LedStripe50]);
        Assert.AreEqual(CorsairLedId.GPU50, LedMappings.GraphicsCard[LedId.GraphicsCard50]);
        Assert.AreEqual(CorsairLedId.HeadsetStandZone9, LedMappings.HeadsetStand[LedId.HeadsetStand9]);
        Assert.AreEqual(CorsairLedId.Mainboard100, LedMappings.Mainboard[LedId.Mainboard100]);
        Assert.AreEqual(CorsairLedId.DRAM12, LedMappings.Memory[LedId.DRAM12]);
        Assert.AreEqual(CorsairLedId.B20, LedMappings.Mouse[LedId.Mouse20]);
        Assert.AreEqual(CorsairLedId.RightLogo, LedMappings.Headset[LedId.Headset2]);
        Assert.ThrowsExactly<InvalidOperationException>(() => LedMappings.Mouse.Add(LedId.Mouse21, CorsairLedId.Logo));
    }

    [TestMethod]
    [DataRow(CorsairDeviceType.Mouse, RGBDeviceType.Mouse, CorsairLedId.B2, LedId.Mouse2)]
    [DataRow(CorsairDeviceType.Headset, RGBDeviceType.Headset, CorsairLedId.LeftLogo, LedId.Headset1)]
    [DataRow(CorsairDeviceType.HeadsetStand, RGBDeviceType.HeadsetStand, CorsairLedId.HeadsetStandZone2, LedId.HeadsetStand2)]
    [DataRow(CorsairDeviceType.MemoryModule, RGBDeviceType.DRAM, CorsairLedId.DRAM3, LedId.DRAM3)]
    [DataRow(CorsairDeviceType.Mainboard, RGBDeviceType.Mainboard, CorsairLedId.Mainboard4, LedId.Mainboard4)]
    [DataRow(CorsairDeviceType.GraphicsCard, RGBDeviceType.GraphicsCard, CorsairLedId.GPU5, LedId.GraphicsCard5)]
    [DataRow(CorsairDeviceType.Touchbar, RGBDeviceType.Keypad, CorsairLedId.Lightbar2, LedId.LedStripe2)]
    public void DevicesUseTheTableOfTheirType(CorsairDeviceType corsairDeviceType, RGBDeviceType deviceType, CorsairLedId corsairLedId, LedId expected)
        => Assert.AreEqual(expected, LedMappings.Create(corsairDeviceType, deviceType, [corsairLedId]).LedIds.Single());

    [TestMethod]
    [DataRow(RGBDeviceType.Fan, LedId.Fan1)]
    [DataRow(RGBDeviceType.LedStripe, LedId.LedStripe1)]
    [DataRow(RGBDeviceType.Cooler, LedId.Cooler1)]
    [DataRow(RGBDeviceType.LedController, LedId.Custom1)]
    [DataRow(RGBDeviceType.Unknown, LedId.Custom1)]
    public void CustomDevicesNumberTheirLedsInTheOrderOfTheSdk(RGBDeviceType deviceType, LedId first)
    {
        CorsairLedId led5 = CorsairLedId.CustomDeviceChannel1Led5;
        CorsairLedId led3 = CorsairLedId.CustomDeviceChannel1Led3;

        LedMapping<CorsairLedId> mapping = LedMappings.Create(CorsairDeviceType.CommanderPro, deviceType, [led5, CorsairLedId.Invalid, led3, led5]);

        Assert.IsTrue(mapping.IsFrozen);
        Assert.AreEqual(2, mapping.Count);
        Assert.AreEqual(led5, mapping[first]);
        Assert.AreEqual(led3, mapping[first + 1]);
    }

    [TestMethod]
    public void AnotherLedSetOrOtherSdkIdsHaveAnotherSignature()
    {
        CorsairDeviceDescriptor fan8 = Describe(Device(CorsairDeviceType.Cooler, "Fan", Leds(CorsairLedId.CustomDeviceChannel1Led1, 8))).Single();
        CorsairDeviceDescriptor fan8Again = Describe(Device(CorsairDeviceType.Cooler, "Fan", Leds(CorsairLedId.CustomDeviceChannel1Led1, 8))).Single();
        CorsairDeviceDescriptor fan8OnChannel2 = Describe(Device(CorsairDeviceType.Cooler, "Fan", Leds(CorsairLedId.CustomDeviceChannel2Led1, 8))).Single();
        CorsairDeviceDescriptor fan12 = Describe(Device(CorsairDeviceType.Cooler, "Fan", Leds(CorsairLedId.CustomDeviceChannel1Led1, 12))).Single();

        Assert.IsNotNull(fan8.LedSignature);
        Assert.AreEqual(fan8.LedSignature, fan8Again.LedSignature);
        Assert.AreNotEqual(fan8.LedSignature, fan12.LedSignature);

        // The same LEDs, written with other SDK ids
        CollectionAssert.AreEquivalent(fan8.LedMapping.LedIds.ToArray(), fan8OnChannel2.LedMapping.LedIds.ToArray());
        Assert.AreNotEqual(fan8.LedSignature, fan8OnChannel2.LedSignature);
    }

    [TestMethod]
    [DataRow(CorsairPhysicalKeyboardLayout.US, KeyboardLayoutType.ANSI)]
    [DataRow(CorsairPhysicalKeyboardLayout.UK, KeyboardLayoutType.ISO)]
    [DataRow(CorsairPhysicalKeyboardLayout.BR, KeyboardLayoutType.ABNT)]
    [DataRow(CorsairPhysicalKeyboardLayout.JP, KeyboardLayoutType.JIS)]
    [DataRow(CorsairPhysicalKeyboardLayout.KR, KeyboardLayoutType.KS)]
    [DataRow((CorsairPhysicalKeyboardLayout)0, KeyboardLayoutType.Unknown)]
    public void KeyboardLayoutsAreMapped(CorsairPhysicalKeyboardLayout layout, KeyboardLayoutType expected)
        => Assert.AreEqual(expected, CorsairKeyboardRGBDeviceInfo.GetLayoutType(layout));

    [TestMethod]
    [DataRow(CorsairLogicalKeyboardLayout.US_Int, "US")]
    [DataRow(CorsairLogicalKeyboardLayout.DE, "DE")]
    [DataRow(CorsairLogicalKeyboardLayout.MEX, "MEX")]
    [DataRow((CorsairLogicalKeyboardLayout)0, null)]
    [DataRow((CorsairLogicalKeyboardLayout)19, null)]
    public void LogicalLayoutsAreMapped(CorsairLogicalKeyboardLayout layout, string expected)
        => Assert.AreEqual(expected, CorsairKeyboardRGBDeviceInfo.GetLogicalLayoutName(layout));

    [TestMethod]
    public void EveryLogicalLayoutHasItsName()
    {
        foreach (CorsairLogicalKeyboardLayout layout in Enum.GetValues<CorsairLogicalKeyboardLayout>())
        {
            string expected = (layout == CorsairLogicalKeyboardLayout.US_Int) ? "US" : layout.ToString();
            Assert.AreEqual(expected, CorsairKeyboardRGBDeviceInfo.GetLogicalLayoutName(layout), layout.ToString());
        }
    }

    [TestMethod]
    public void TheKeyboardKeepsItsLayout()
    {
        CorsairSdkDevice keyboard = Device(CorsairDeviceType.Keyboard, "K70", Leds(CorsairLedId.Escape, 3))
                                    with { PhysicalLayout = (int)CorsairPhysicalKeyboardLayout.UK, LogicalLayout = (int)CorsairLogicalKeyboardLayout.DE };

        CorsairKeyboardRGBDeviceInfo info = new(Describe(keyboard).Single(), "Corsair K70");

        Assert.AreEqual(KeyboardLayoutType.ISO, info.Layout);
        Assert.AreEqual(CorsairLogicalKeyboardLayout.DE, info.CorsairLogicalLayout);
        Assert.AreEqual("DE", info.LogicalLayout);
        Assert.AreEqual("{TEST-ID}", info.DeviceId);
        Assert.AreEqual(3, info.CorsairDeviceIndex);
        Assert.AreEqual(3, info.LedCount);
    }

    [TestMethod]
    public void TheMouseKeepsItsLayout()
    {
        CorsairSdkDevice mouse = Device(CorsairDeviceType.Mouse, "M65", Leds(CorsairLedId.B1, 2)) with { PhysicalLayout = (int)CorsairPhysicalMouseLayout.Zones2 };

        CorsairMouseRGBDeviceInfo info = new(Describe(mouse).Single(), "Corsair M65");

        Assert.AreEqual(CorsairPhysicalMouseLayout.Zones2, info.PhysicalLayout);
        Assert.AreEqual(RGBDeviceType.Mouse, info.DeviceType);
    }

    [TestMethod]
    public unsafe void TheNativeDeviceIsRead()
    {
        byte[] model = Encoding.ASCII.GetBytes("Commander PRO\0");
        _CorsairChannelDeviceInfo[] channelDevices = [new() { type = CorsairChannelDeviceType.FanLL, deviceLedCount = 16 }, new() { type = CorsairChannelDeviceType.Strip, deviceLedCount = 10 }];
        _CorsairLedPosition[] positions =
        [
            new() { ledId = CorsairLedId.CustomDeviceChannel1Led1, left = 1.5, top = 2.5, width = 3, height = 4 },
            new() { ledId = CorsairLedId.CustomDeviceChannel1Led2, left = 20, top = 30, width = 0, height = 0.2 }
        ];

        fixed (byte* modelPtr = model)
        fixed (_CorsairChannelDeviceInfo* channelDevicesPtr = channelDevices)
        fixed (_CorsairLedPosition* positionsPtr = positions)
        {
            _CorsairChannelInfo[] channelInfos = [new() { totalLedsCount = 26, devicesCount = 2, devices = channelDevicesPtr }, new() { totalLedsCount = 0, devicesCount = 3, devices = null }];
            fixed (_CorsairChannelInfo* channelsPtr = channelInfos)
            {
                _CorsairDeviceInfo info = new()
                                          {
                                              type = CorsairDeviceType.CommanderPro,
                                              model = modelPtr,
                                              physicalLayout = 2,
                                              logicalLayout = 9,
                                              capsMask = (int)(CorsairDeviceCaps.Lighting | CorsairDeviceCaps.PropertyLookup),
                                              ledsCount = 26,
                                              channels = new _CorsairChannelsInfo { channelsCount = 2, channels = channelsPtr }
                                          };
                Encoding.ASCII.GetBytes("{ABC-123}", new Span<byte>(info.deviceId, _CUESDK.CORSAIR_DEVICE_ID_MAX));
                _CorsairLedPositions ledPositions = new() { numberOfLed = 2, pLedPosition = positionsPtr };

                CorsairSdkDevice device = CorsairSdkDevice.From(7, &info, &ledPositions)!;

                Assert.AreEqual((7, "{ABC-123}", "Commander PRO", CorsairDeviceType.CommanderPro, 26), (device.Index, device.Id, device.Model, device.Type, device.LedCount));
                Assert.AreEqual((2, 9), (device.PhysicalLayout, device.LogicalLayout));

                Assert.HasCount(2, device.Channels);
                Assert.AreEqual(26, device.Channels[0].LedCount);
                CollectionAssert.AreEqual(new[] { new CorsairChannelDevice(CorsairChannelDeviceType.FanLL, 16), new CorsairChannelDevice(CorsairChannelDeviceType.Strip, 10) }, device.Channels[0].Devices.ToArray());
                Assert.IsEmpty(device.Channels[1].Devices);

                Assert.AreEqual(new CorsairLedPosition(CorsairLedId.CustomDeviceChannel1Led1, new Rectangle(1.5f, 2.5f, 3, 4)), device.Leds[0]);

                // The SDK reports some sizes as 0
                Assert.AreEqual(new CorsairLedPosition(CorsairLedId.CustomDeviceChannel1Led2, new Rectangle(20, 30, 10, 10)), device.Leds[1]);

                Assert.IsEmpty(CorsairSdkDevice.From(7, &info, null)!.Leds);
            }
        }
    }

    [TestMethod]
    public unsafe void DevicesWithoutLightingAreSkipped()
    {
        _CorsairDeviceInfo info = new() { type = CorsairDeviceType.Headset, capsMask = (int)CorsairDeviceCaps.PropertyLookup };

        Assert.IsNull(CorsairSdkDevice.From(0, &info, null));
    }

    [TestMethod]
    public unsafe void TheDeviceIdEndsWithTheBuffer()
    {
        _CorsairDeviceInfo info = new() { type = CorsairDeviceType.Mouse, capsMask = (int)CorsairDeviceCaps.Lighting };
        new Span<byte>(info.deviceId, _CUESDK.CORSAIR_DEVICE_ID_MAX).Fill((byte)'x');

        CorsairSdkDevice device = CorsairSdkDevice.From(0, &info, null)!;

        Assert.AreEqual(new string('x', _CUESDK.CORSAIR_DEVICE_ID_MAX), device.Id);
        Assert.AreEqual(string.Empty, device.Model);
        Assert.IsEmpty(device.Channels);
    }

    [TestMethod]
    public unsafe void TheProtocolDetailsAreRead()
    {
        byte[] sdkVersion = Encoding.ASCII.GetBytes("3.0.355\0");

        fixed (byte* sdkVersionPtr = sdkVersion)
        {
            _CorsairProtocolDetails nativeDetails = new() { sdkVersion = sdkVersionPtr, serverVersion = null, sdkProtocolVersion = 16, serverProtocolVersion = 0, breakingChanges = 1 };

            CorsairProtocolDetails details = new(nativeDetails);

            Assert.AreEqual(("3.0.355", null, 16, 0, true), (details.SdkVersion, details.ServerVersion, details.SdkProtocolVersion, details.ServerProtocolVersion, details.BreakingChanges));
        }
    }

    [TestMethod]
    [DataRow(CorsairError.Success, UpdateResult.Ok)]
    [DataRow(CorsairError.ServerNotFound, UpdateResult.SessionLost)]
    [DataRow(CorsairError.ProtocolHandshakeMissing, UpdateResult.SessionLost)]
    [DataRow(CorsairError.NoControl, UpdateResult.Retry)]
    [DataRow(CorsairError.IncompatibleProtocol, UpdateResult.Retry)]
    [DataRow(CorsairError.InvalidArguments, UpdateResult.Retry)]
    public void WriteErrorsAreMapped(CorsairError error, UpdateResult expected)
        => Assert.AreEqual(expected, CorsairUpdateQueue.GetResult(error));

    [TestMethod]
    public void TheNativeStructsHaveTheSizesOfTheSDK()
    {
        Assert.AreEqual(176, Unsafe.SizeOf<_CorsairDeviceInfo>());
        Assert.AreEqual(16, Unsafe.SizeOf<_CorsairChannelsInfo>());
        Assert.AreEqual(16, Unsafe.SizeOf<_CorsairChannelInfo>());
        Assert.AreEqual(8, Unsafe.SizeOf<_CorsairChannelDeviceInfo>());
        Assert.AreEqual(16, Unsafe.SizeOf<_CorsairLedPositions>());
        Assert.AreEqual(40, Unsafe.SizeOf<_CorsairLedPosition>());
        Assert.AreEqual(16, Unsafe.SizeOf<_CorsairLedColor>());
        Assert.AreEqual(32, Unsafe.SizeOf<_CorsairProtocolDetails>());
    }

    [TestMethod]
    public void TheProviderStartsStopped()
    {
        using CorsairLegacyDeviceProvider provider = new();

        Assert.AreEqual("CorsairLegacy", provider.Name);
        Assert.AreEqual(ProviderState.Stopped, provider.State);
        Assert.IsFalse(provider.SupportsControlHandoff);
        Assert.IsNull(provider.ProtocolDetails);
    }

    [TestMethod]
    public async Task TheHandshakeIsDoneAndTheLayerIsAboveCUE()
    {
        await using CorsairLegacyFixture fixture = new();

        await fixture.Surface.AddProviderAsync(fixture.Provider);

        Assert.AreEqual(FakeCUESDK.SERVER_VERSION, ((CorsairLegacyDeviceProvider)fixture.Provider).ProtocolDetails?.ServerVersion);
        Assert.AreEqual(128, fixture.Sdk.LayerPriority);
    }

    [TestMethod]
    public async Task WithoutCUETheProviderIsUnavailable()
    {
        await using CorsairLegacyFixture fixture = new();
        fixture.Sdk.IsRunning = false;

        ProviderStartResult result = await fixture.Provider.StartAsync();

        Assert.AreEqual(ProviderState.Unavailable, result.State);
        Assert.AreEqual(ProviderProblemKind.ServiceUnavailable, result.Problems.Single().Kind);
    }

    [TestMethod]
    public async Task ACUEWithBreakingChangesIsntUsed()
    {
        await using CorsairLegacyFixture fixture = new();
        fixture.Sdk.BreakingChanges = true;

        ProviderStartResult result = await fixture.Provider.StartAsync();

        Assert.AreEqual(ProviderState.Unavailable, result.State);
        Assert.IsEmpty(fixture.Provider.Devices);
    }

    [TestMethod]
    public async Task AFailedFlushIsWrittenAgain()
    {
        await using CorsairLegacyFixture fixture = new();
        await fixture.Surface.AddProviderAsync(fixture.Provider);
        IRGBDevice device = fixture.Provider.Devices.Single();

        // The colors of the failed flush are lost in the SDK, the device has to write them again
        fixture.Sdk.FailFlushes(1, CorsairError.NoControl);
        device.Submit([.. Enumerable.Repeat(ProviderFixture.COLOR, device.Leds.Count)]);
        fixture.Surface.Update();

        await fixture.WaitUntilAsync(() => fixture.HasReceived(device), "the colors are received");
        Assert.AreEqual(0, fixture.Sdk.FailingFlushes);
        Assert.AreEqual(DeviceConnectionState.Connected, device.ConnectionState);
    }

    [TestMethod]
    public async Task ARestartOfCUEIsNoticedWhileTheColorsDontChange()
    {
        await using CorsairLegacyFixture fixture = new();
        await fixture.Surface.AddProviderAsync(fixture.Provider);
        IRGBDevice device = fixture.Provider.Devices.Single();
        device.Submit([.. Enumerable.Repeat(ProviderFixture.COLOR, device.Leds.Count)]);
        fixture.Surface.Update();
        await fixture.WaitUntilAsync(() => fixture.HasReceived(device), "the colors are received");

        // Nothing is written after the restart, the heartbeat finds the lost session and the colors are sent again after the new handshake
        fixture.Sdk.IsRunning = false;
        fixture.Sdk.IsRunning = true;
        fixture.ClearReceived();

        await fixture.WaitUntilAsync(() => fixture.HasReceived(device), "the colors are received again");
        Assert.AreEqual(ProviderState.Ready, fixture.Provider.State);
    }

    [TestMethod]
    public async Task AReboundDeviceUsesTheReloadedSDK()
    {
        await using CorsairLegacyFixture fixture = new();
        await fixture.Surface.AddProviderAsync(fixture.Provider);
        CorsairRGBDevice device = (CorsairRGBDevice)fixture.Provider.Devices.Single();
        _CUESDK oldSdk = GetSdk(device);

        await fixture.LoseSessionAsync();
        await fixture.WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Connected, "the device is connected again");

        // The fake stays loaded by the test, so writing through the freed library would not fail here
        Assert.AreSame(device, fixture.Provider.Devices.Single());
        Assert.IsTrue(oldSdk.Library.IsClosed);
        Assert.IsFalse(GetSdk(device).Library.IsClosed);

        static _CUESDK GetSdk(CorsairRGBDevice device)
            => (_CUESDK)typeof(CorsairUpdateQueue).GetField("_sdk", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(device.DeviceQueue)!;
    }

    [TestMethod]
    public async Task TheFirstChannelDeviceOfAControllerWithoutLedsStartsAtTheTopLeft()
    {
        // All LEDs of the Commander PRO belong to its strip, so the strip starts at led offset 0
        await using CorsairLegacyFixture fixture = new();
        await fixture.Surface.AddProviderAsync(fixture.Provider);

        IRGBDevice strip = fixture.Provider.Devices.Single();
        Assert.AreEqual(new Point(0, 0), strip.Leds.First().Location);
        Assert.AreEqual(new Point(10, 0), strip.Leds.Skip(1).First().Location);
    }

    #endregion
}
