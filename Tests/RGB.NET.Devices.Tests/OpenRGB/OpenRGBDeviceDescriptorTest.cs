using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.OpenRGB;

namespace RGB.NET.Devices.Tests.OpenRGB;

[TestClass]
public class OpenRGBDeviceDescriptorTest
{
    #region Constants

    private const RGBDeviceType PER_ZONE = RGBDeviceType.LedStripe | RGBDeviceType.Mainboard | RGBDeviceType.Speaker;

    #endregion

    #region Helper

    private static OpenRGBControllerData Data(TestController controller) => OpenRGBControllerData.Parse(controller.Serialize(4), 4);

    private static OpenRGBDeviceDescriptor[] Describe(TestController controller)
    {
        OpenRGBControllerData data = Data(controller);
        return [.. OpenRGBDeviceDescriptor.Describe("OpenRGB", "pc", OpenRGBDeviceDescriptor.GetControllerKey(data), data, PER_ZONE)];
    }

    #endregion

    #region Tests

    [TestMethod]
    public void TheKeyIsMadeOfLocationAndSerial()
    {
        TestController controller = TestController.Create(6, "Vendor Mouse", "HID: /dev/hidraw2", "M1", true, new TestZone("Body", 2));

        OpenRGBDeviceDescriptor descriptor = Describe(controller).Single();
        Assert.AreEqual(new DeviceId("OpenRGB", "server:pc/location:HID: /dev/hidraw2/serial:M1"), descriptor.Id);
        Assert.AreEqual("pc", descriptor.ServerKey);
        Assert.AreEqual("location:HID: /dev/hidraw2/serial:M1", descriptor.ControllerKey);
        Assert.AreEqual("location:HID: /dev/hidraw2", OpenRGBDeviceDescriptor.GetControllerKey(Data(controller with { Serial = "" })));
        Assert.AreEqual("serial:M1", OpenRGBDeviceDescriptor.GetControllerKey(Data(controller with { Location = " " })));
        Assert.AreEqual("name:Vendor Mouse", OpenRGBDeviceDescriptor.GetControllerKey(Data(controller with { Location = "", Serial = "" })));
    }

    [TestMethod]
    public void ControlCharactersAreNoPartOfTheKey()
    {
        TestController controller = TestController.Create(6, "Vendor\u0001 Mouse", "HID: /dev/hidraw2", "M1", true, new TestZone("Body", 2));

        Assert.AreEqual("location:HID: /dev/hidraw2", OpenRGBDeviceDescriptor.GetControllerKey(Data(controller with { Serial = "M\u00011" })));
        Assert.AreEqual("serial:M1", OpenRGBDeviceDescriptor.GetControllerKey(Data(controller with { Location = "HID\u007F" })));
        Assert.AreEqual("name:Vendor Mouse", OpenRGBDeviceDescriptor.GetControllerKey(Data(controller with { Location = "\u0002", Serial = "\u0003" })));
        Assert.AreEqual("location:HID: /dev/hidraw2/serial:M1", OpenRGBDeviceDescriptor.GetControllerKey(Data(controller with { Serial = "M1\r\n" })));

        // The reported values stay as they are
        Assert.AreEqual("M\u00011", Describe(controller with { Serial = "M\u00011" }).Single().Serial);
    }

    [TestMethod]
    public void TheDeviceDescribesItsTypeAndModel()
    {
        TestController controller = TestController.Create(6, "Vendor Mouse", "HID: /dev/hidraw2", "M1", true, new TestZone("Body", 2));

        OpenRGBDeviceDescriptor descriptor = Describe(controller).Single();

        Assert.AreEqual(RGBDeviceType.Mouse, descriptor.DeviceType);
        Assert.AreEqual("Vendor", descriptor.Manufacturer);
        Assert.AreEqual("Mouse", descriptor.Model);
        Assert.AreEqual("Description", descriptor.Description);
        Assert.AreEqual("1.0", descriptor.Version);
        Assert.AreEqual("M1", descriptor.Serial);
        Assert.AreEqual("HID: /dev/hidraw2", descriptor.Location);
        Assert.IsNull(descriptor.Zone);

        OpenRGBDeviceDescriptor withoutVendor = Describe(controller with { Vendor = "" }).Single();
        Assert.AreEqual("OpenRGB", withoutVendor.Manufacturer);
        Assert.AreEqual("Vendor Mouse", withoutVendor.Model);
    }

    [TestMethod]
    [DataRow(0, RGBDeviceType.Mainboard)]
    [DataRow(1, RGBDeviceType.DRAM)]
    [DataRow(4, RGBDeviceType.LedStripe)]
    [DataRow(7, RGBDeviceType.Mousepad)]
    [DataRow(10, RGBDeviceType.GameController)]
    [DataRow(11, RGBDeviceType.Unknown)]
    [DataRow(14, RGBDeviceType.Unknown)]
    [DataRow(15, RGBDeviceType.Chassis)]
    [DataRow(18, RGBDeviceType.Keypad)]
    [DataRow(20, RGBDeviceType.Monitor)]
    [DataRow(-1, RGBDeviceType.Unknown)]
    public void DeviceTypesAreMapped(int type, RGBDeviceType expected) => Assert.AreEqual(expected, OpenRGBDeviceDescriptor.GetDeviceType(type));

    [TestMethod]
    public void MatrixLedsAreMappedByTheirName()
    {
        TestController controller = TestController.Create(5, "Vendor Keyboard", "HID: /dev/hidraw1", "", true,
                                                          new TestZone("Keys", 4, [0, 1, uint.MaxValue, 2, 3, uint.MaxValue], 2),
                                                          new TestZone("Logo", 1));
        controller = controller with { LedNames = ["Key: Escape", "Key: Enter", "Key: Enter (ISO)", "Something else", "Logo"] };

        OpenRGBDeviceDescriptor descriptor = Describe(controller).Single();

        // The ISO enter maps to the id the ANSI one already has
        CollectionAssert.AreEqual(new[] { LedId.Keyboard_Escape, LedId.Keyboard_Enter, LedId.Keyboard_Custom1, LedId.Keyboard_Custom2, LedId.Keyboard_Custom3 },
                                  descriptor.Leds.Select(x => x.Id).ToArray());
        CollectionAssert.AreEqual(new[] { 0, 1, 2, 3, 4 }, descriptor.Leds.Select(x => x.Index).ToArray());
        CollectionAssert.AreEqual(new[] { new Point(0, 0), new Point(20, 0), new Point(0, 20), new Point(20, 20), new Point(0, 60) },
                                  descriptor.Leds.Select(x => x.Location).ToArray());
    }

    [TestMethod]
    public void TypesSplitPerZoneGetADevicePerZone()
    {
        TestController controller = TestController.Create(0, "Vendor Board", "I2C: 0x71", "", true, new TestZone("Header 1", 3), new TestZone("Empty", 0), new TestZone("Header 2", 2));

        OpenRGBDeviceDescriptor[] descriptors = Describe(controller);

        CollectionAssert.AreEqual(new[] { "server:pc/location:I2C: 0x71/zone:0", "server:pc/location:I2C: 0x71/zone:2" }, descriptors.Select(x => x.Id.HardwareKey).ToArray());
        CollectionAssert.AreEqual(new[] { "Board Header 1", "Board Header 2" }, descriptors.Select(x => x.Model).ToArray());
        CollectionAssert.AreEqual(new[] { 0, 3 }, descriptors.Select(x => x.LedOffset).ToArray());
        CollectionAssert.AreEqual(new[] { LedId.Mainboard1, LedId.Mainboard2 }, descriptors[1].Leds.Select(x => x.Id).ToArray());
        CollectionAssert.AreEqual(new[] { 0, 1 }, descriptors[1].Leds.Select(x => x.Index).ToArray());
        Assert.IsTrue(descriptors.All(x => x.ControllerKey == "location:I2C: 0x71"));
    }

    [TestMethod]
    public void ZonesWithSegmentsGetADevicePerSegment()
    {
        TestController controller = TestController.Create(5, "Vendor Keyboard", "HID: /dev/hidraw1", "", true,
                                                          new TestZone("Keys", 2),
                                                          new TestZone("Strip", 6, null, 1, new TestSegment("Left", 1, 2), new TestSegment("Broken", 5, 2), new TestSegment("Right", 3, 3)));

        OpenRGBDeviceDescriptor[] descriptors = Describe(controller);

        CollectionAssert.AreEqual(new[] { "server:pc/location:HID: /dev/hidraw1/zone:0", "server:pc/location:HID: /dev/hidraw1/zone:1/segment:0", "server:pc/location:HID: /dev/hidraw1/zone:1/segment:2" },
                                  descriptors.Select(x => x.Id.HardwareKey).ToArray());
        CollectionAssert.AreEqual(new[] { 0, 3, 5 }, descriptors.Select(x => x.LedOffset).ToArray());
        CollectionAssert.AreEqual(new[] { "Keyboard Keys", "Keyboard Left", "Keyboard Right" }, descriptors.Select(x => x.Model).ToArray());
        Assert.AreEqual("Strip", descriptors[2].Zone);
        Assert.AreEqual("Right", descriptors[2].Segment);
        Assert.HasCount(3, descriptors[2].Leds);
    }

    [TestMethod]
    public void OtherDevicesHaveAZonePerRow()
    {
        TestController controller = TestController.Create(6, "Vendor Mouse", "HID: /dev/hidraw2", "", true, new TestZone("Wheel", 1), new TestZone("Body", 2));

        OpenRGBDeviceDescriptor descriptor = Describe(controller).Single();

        CollectionAssert.AreEqual(new[] { new Point(0, 0), new Point(0, 20), new Point(20, 20) }, descriptor.Leds.Select(x => x.Location).ToArray());
        CollectionAssert.AreEqual(new[] { LedId.Mouse1, LedId.Mouse2, LedId.Mouse3 }, descriptor.Leds.Select(x => x.Id).ToArray());
    }

    [TestMethod]
    public void CasesAreChassis()
    {
        TestController controller = TestController.Create(15, "Vendor Case", "HID: /dev/hidraw3", "", true, new TestZone("Front", 2));

        OpenRGBDeviceDescriptor descriptor = Describe(controller).Single();

        Assert.AreEqual(RGBDeviceType.Chassis, descriptor.DeviceType);
        CollectionAssert.AreEqual(new[] { LedId.Chassis1, LedId.Chassis2 }, descriptor.Leds.Select(x => x.Id).ToArray());
    }

    [TestMethod]
    public void LedsWithOtherIndicesChangeTheSignature()
    {
        TestController controller = TestController.Create(5, "Vendor Keyboard", "HID: /dev/hidraw1", "", true, new TestZone("Keys", 2, [0, 1], 1));
        OpenRGBDeviceDescriptor descriptor = Describe(controller with { LedNames = ["Key: Escape", "Key: Enter"] }).Single();
        OpenRGBDeviceDescriptor swapped = Describe(controller with { LedNames = ["Key: Enter", "Key: Escape"] }).Single();

        CollectionAssert.AreEquivalent(descriptor.Leds.Select(x => x.Id).ToArray(), swapped.Leds.Select(x => x.Id).ToArray());
        Assert.AreNotEqual(descriptor.LedSignature, swapped.LedSignature);
    }

    [TestMethod]
    public void ResizedZonesChangeTheSignature()
    {
        TestController controller = TestController.Create(6, "Vendor Mouse", "HID: /dev/hidraw2", "", true, new TestZone("Body", 2));

        Assert.AreEqual(Describe(controller).Single().LedSignature, Describe(controller).Single().LedSignature);
        Assert.AreNotEqual(Describe(controller).Single().LedSignature, Describe(TestController.Create(6, "Vendor Mouse", "HID: /dev/hidraw2", "", true, new TestZone("Body", 3))).Single().LedSignature);
    }

    [TestMethod]
    public void LedsBeyondTheIdsOfTheTypeGetGeneralOnes()
    {
        OpenRGBDeviceDescriptor descriptor = Describe(TestController.Create(5, "Vendor Keyboard", "HID: /dev/hidraw1", "", true, new TestZone("Keys", 128 + 1024 + 1))).Single();

        Assert.AreEqual(LedId.Keyboard_Custom128, descriptor.Leds[127].Id);
        Assert.AreEqual(LedId.Custom1, descriptor.Leds[128].Id);
        Assert.AreEqual(LedId.Custom1024, descriptor.Leds[128 + 1023].Id);
        Assert.AreEqual(LedId.Unknown1, descriptor.Leds[128 + 1024].Id);
        Assert.AreEqual(0, descriptor.SkippedLedCount);
    }

    [TestMethod]
    public void LedsWithoutAnIdLeftAreSkipped()
    {
        // Unknown types start with the general ids
        OpenRGBDeviceDescriptor descriptor = Describe(TestController.Create(11, "Vendor Matrix", "HID: /dev/hidraw1", "", true, new TestZone("Matrix", 3000))).Single();

        Assert.HasCount(2048, descriptor.Leds);
        Assert.AreEqual(LedId.Unknown1024, descriptor.Leds[^1].Id);
        Assert.AreEqual(3000 - 2048, descriptor.SkippedLedCount);
        Assert.IsTrue(descriptor.Leds.All(x => Enum.IsDefined(x.Id)));
    }

    [TestMethod]
    public void ControllersWithoutLedsHaveNoDevice()
        => Assert.IsEmpty(Describe(TestController.Create(6, "Vendor Mouse", "HID: /dev/hidraw2", "", true, new TestZone("Body", 0))));

    [TestMethod]
    public void ZonesWithMoreLedsThanTheControllerAreRejected()
    {
        TestController controller = TestController.Create(6, "Vendor Mouse", "HID: /dev/hidraw2", "", true, new TestZone("Body", 3));

        Assert.ThrowsExactly<InvalidDataException>(() => Describe(controller with { LedNames = ["LED 0"] }));
    }

    [TestMethod]
    public void ZoneCountsThatOverflowTogetherAreRejected()
    {
        // Summed up they wrap to -2, the matrix keeps the old code from looping over them
        TestController controller = new(6, "Vendor Mouse", "Vendor", "", "HID: /dev/hidraw2", ["Direct"], 0,
                                        [new TestZone("Body", int.MaxValue, [0]), new TestZone("Logo", int.MaxValue)], []);

        Assert.ThrowsExactly<InvalidDataException>(() => Describe(controller));
    }

    #endregion
}
