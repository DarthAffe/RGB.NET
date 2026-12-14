using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.DynamicLighting;

namespace RGB.NET.Devices.Tests.DynamicLighting;

[TestClass]
public class DynamicLightingDeviceDescriptorTest
{
    #region Helper

    private static ProxyDevice Device(string kind, params ProxyLamp[] lamps)
        => new() { Device = 7, Id = "\\\\?\\HID#Test", Name = " Test Device ", VendorId = 0x1209, ProductId = 1, Version = 0x102, Kind = kind, MinUpdateInterval = 16.5, Lamps = [.. lamps] };

    private static ProxyLamp Lamp(double x, double y, int usage = 0, int virtualKey = 0) => new() { X = x, Y = y, Usage = usage, VirtualKey = virtualKey };

    private static DynamicLightingDeviceDescriptor Describe(ProxyDevice device) => DynamicLightingDeviceDescriptor.Create("DynamicLighting", device);

    #endregion

    #region Tests

    [TestMethod]
    public void TheDeviceIsDescribed()
    {
        DynamicLightingDeviceDescriptor descriptor = Describe(Device("keyboard", Lamp(10, 10, 0x04)));

        Assert.AreEqual(new DeviceId("DynamicLighting", "interface:\\\\?\\HID#Test"), descriptor.Id);
        Assert.AreEqual(RGBDeviceType.Keyboard, descriptor.DeviceType);
        Assert.AreEqual("Dynamic Lighting", descriptor.Manufacturer);
        Assert.AreEqual("Test Device", descriptor.Model);
        Assert.AreEqual(7, descriptor.Handle);
        Assert.AreEqual(new UsbId(0x1209, 1), descriptor.UsbId);
        Assert.AreEqual(0x102, descriptor.HardwareVersion);
        Assert.AreEqual(TimeSpan.FromMilliseconds(16.5), descriptor.MinUpdateInterval);
        Assert.AreEqual(1, descriptor.LampCount);
    }

    [TestMethod]
    public void DevicesWithoutUsbIdHaveNone()
    {
        ProxyDevice device = Device("keyboard", Lamp(10, 10, 0x04));
        device.VendorId = 0;
        device.ProductId = 0;

        Assert.IsNull(Describe(device).UsbId);
    }

    [TestMethod]
    public void DevicesWithoutLampsOrIdAreSkipped()
    {
        Assert.IsNull(Describe(Device("keyboard")));

        ProxyDevice withoutId = Device("keyboard", Lamp(0, 0));
        withoutId.Id = "";
        Assert.IsNull(Describe(withoutId));
    }

    [TestMethod]
    public void KeysAreMappedByTheirUsage()
    {
        DynamicLightingDeviceDescriptor descriptor = Describe(Device("keyboard",
                                                                     Lamp(10, 10, 0x04), // A
                                                                     Lamp(20, 10, 0x04), // A second lamp under A
                                                                     Lamp(30, 10),       // No key
                                                                     Lamp(40, 10, 0x1D), // Z, wherever the layout puts it
                                                                     Lamp(50, 10, 0x64), // The ISO key
                                                                     Lamp(60, 10, 0x1E), // 1
                                                                     Lamp(70, 10, 0x45), // F12
                                                                     Lamp(80, 10, 0x73), // F24
                                                                     Lamp(90, 10, 0, 0xAD), // Mute, only known by its virtual key
                                                                     Lamp(100, 10, 0x3B0))); // No key RGB.NET knows

        CollectionAssert.AreEqual(new[]
                                  {
                                      LedId.Keyboard_A, LedId.Keyboard_Custom1, LedId.Keyboard_Custom2, LedId.Keyboard_Z, LedId.Keyboard_NonUsBackslash, LedId.Keyboard_1,
                                      LedId.Keyboard_F12, LedId.Keyboard_F24, LedId.Keyboard_MediaMute, LedId.Keyboard_Custom3
                                  },
                                  descriptor.Leds.Select(x => x.Id).ToArray());
        CollectionAssert.AreEqual(Enumerable.Range(0, 10).ToArray(), descriptor.Leds.Select(x => x.Index).ToArray());
    }

    [TestMethod]
    public void EveryUsageMapsToANamedLed()
    {
        foreach (int usage in Enumerable.Range(0, 256))
        {
            DynamicLightingDeviceDescriptor descriptor = Describe(Device("keyboard", Lamp(0, 0, usage)));
            LedId id = descriptor.Leds[0].Id;

            Assert.IsTrue(Enum.IsDefined(id), $"Usage 0x{usage:X2} maps to {(int)id:X8}.");
            if ((usage >= 0x04) && (usage <= 0x1D))
                Assert.AreEqual($"Keyboard_{(char)('A' + (usage - 0x04))}", id.ToString());
        }
    }

    [TestMethod]
    public void OnlyKeyboardsMapKeys()
    {
        DynamicLightingDeviceDescriptor descriptor = Describe(Device("mouse", Lamp(0, 0, 0x04), Lamp(10, 0, 0x05)));

        CollectionAssert.AreEqual(new[] { LedId.Mouse1, LedId.Mouse2 }, descriptor.Leds.Select(x => x.Id).ToArray());
    }

    [TestMethod]
    [DataRow("keyboard", RGBDeviceType.Keyboard, LedId.Keyboard_Custom1)]
    [DataRow("mouse", RGBDeviceType.Mouse, LedId.Mouse1)]
    [DataRow("gameController", RGBDeviceType.GameController, LedId.GameController1)]
    [DataRow("chassis", RGBDeviceType.Chassis, LedId.Chassis1)]
    [DataRow("wearable", RGBDeviceType.Wearable, LedId.Wearable1)]
    [DataRow("furniture", RGBDeviceType.Furniture, LedId.Furniture1)]
    [DataRow("art", RGBDeviceType.Art, LedId.Art1)]
    [DataRow("headset", RGBDeviceType.Headset, LedId.Headset1)]
    [DataRow("speaker", RGBDeviceType.Speaker, LedId.Speaker1)]
    [DataRow("undefined", RGBDeviceType.Unknown, LedId.Unknown1)]
    [DataRow("peripheral", RGBDeviceType.Unknown, LedId.Unknown1)]
    [DataRow("scene", RGBDeviceType.Unknown, LedId.Unknown1)]
    [DataRow("notification", RGBDeviceType.Unknown, LedId.Unknown1)]
    [DataRow("microphone", RGBDeviceType.Unknown, LedId.Unknown1)]
    [DataRow("somethingNew", RGBDeviceType.Unknown, LedId.Unknown1)]
    public void KindsAreMapped(string kind, RGBDeviceType deviceType, LedId firstLed)
    {
        DynamicLightingDeviceDescriptor descriptor = Describe(Device(kind, Lamp(0, 0), Lamp(10, 0)));

        Assert.AreEqual(deviceType, descriptor.DeviceType);
        CollectionAssert.AreEqual(new[] { firstLed, firstLed + 1 }, descriptor.Leds.Select(x => x.Id).ToArray());
    }

    [TestMethod]
    public void LampsBeyondTheRangeContinueInCustom()
    {
        DynamicLightingDeviceDescriptor descriptor = Describe(Device("chassis", [.. Enumerable.Range(0, 130).Select(i => Lamp(i * 10, 0))]));

        CollectionAssert.AreEqual(new[] { LedId.Chassis128, LedId.Custom1, LedId.Custom2 }, descriptor.Leds.Skip(127).Select(x => x.Id).ToArray());
        Assert.AreEqual(130, descriptor.LedMapping.Count);
    }

    [TestMethod]
    public void TheLedsAreCenteredOnTheLamps()
    {
        DynamicLightingDeviceDescriptor inside = Describe(Device("chassis", Lamp(10, 20), Lamp(30, 40)));
        CollectionAssert.AreEqual(new[] { new Point(5, 15), new Point(25, 35) }, inside.Leds.Select(x => x.Location).ToArray());
        Assert.AreEqual(new Size(10), inside.Leds[0].Size);

        // A lamp at the edge would put its LED outside, all move
        DynamicLightingDeviceDescriptor atTheEdge = Describe(Device("chassis", Lamp(0, 2), Lamp(20, 30)));
        CollectionAssert.AreEqual(new[] { new Point(0, 0), new Point(20, 28) }, atTheEdge.Leds.Select(x => x.Location).ToArray());
    }

    [TestMethod]
    public void TheSignatureFollowsTheLeds()
    {
        DynamicLightingDeviceDescriptor three = Describe(Device("keyboard", Lamp(0, 0, 0x04), Lamp(10, 0, 0x05), Lamp(20, 0, 0x06)));

        ProxyDevice replugged = Device("keyboard", Lamp(0, 0, 0x04), Lamp(10, 0, 0x05), Lamp(20, 0, 0x06));
        replugged.Device = 8;
        DynamicLightingDeviceDescriptor sameOnOtherHandle = Describe(replugged);

        DynamicLightingDeviceDescriptor four = Describe(Device("keyboard", Lamp(0, 0, 0x04), Lamp(10, 0, 0x05), Lamp(20, 0, 0x06), Lamp(30, 0, 0x07)));

        Assert.AreEqual(three.LedSignature, sameOnOtherHandle.LedSignature);
        Assert.AreNotEqual(three.LedSignature, four.LedSignature);
    }

    [TestMethod]
    public void LampsInAnotherOrderChangeTheSignature()
    {
        DynamicLightingDeviceDescriptor descriptor = Describe(Device("keyboard", Lamp(0, 0, 0x04), Lamp(10, 0, 0x05)));
        DynamicLightingDeviceDescriptor reordered = Describe(Device("keyboard", Lamp(10, 0, 0x05), Lamp(0, 0, 0x04)));

        CollectionAssert.AreEquivalent(descriptor.Leds.Select(x => x.Id).ToArray(), reordered.Leds.Select(x => x.Id).ToArray());
        Assert.AreNotEqual(descriptor.LedSignature, reordered.LedSignature);
    }

    #endregion
}
