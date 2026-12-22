using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Devices.OpenRGB;

namespace RGB.NET.Devices.Tests.OpenRGB;

[TestClass]
public class OpenRGBControllerDataTest
{
    #region Helper

    private static TestController Keyboard()
        => TestController.Create(5, "Vendor Keyboard", "HID: /dev/hidraw1", "KB123", true,
                                 new TestZone("Keys", 3, [0, 1, uint.MaxValue, 2], 2),
                                 new TestZone("Logo", 1),
                                 new TestZone("Strip", 4, null, 1, new TestSegment("Left", 0, 2), new TestSegment("Right", 2, 2)));

    #endregion

    #region Tests

    [TestMethod]
    [DataRow(0u)]
    [DataRow(1u)]
    [DataRow(2u)]
    [DataRow(3u)]
    [DataRow(4u)]
    public void EveryProtocolVersionIsRead(uint version)
    {
        TestController controller = Keyboard();

        OpenRGBControllerData data = OpenRGBControllerData.Parse(controller.Serialize(version), version);

        Assert.AreEqual(5, data.Type);
        Assert.AreEqual("Vendor Keyboard", data.Name);
        Assert.AreEqual(version >= 1 ? "Vendor" : string.Empty, data.Vendor);
        Assert.AreEqual("Description", data.Description);
        Assert.AreEqual("1.0", data.Version);
        Assert.AreEqual("KB123", data.Serial);
        Assert.AreEqual("HID: /dev/hidraw1", data.Location);
        Assert.AreEqual(0, data.ActiveMode);
        CollectionAssert.AreEqual(controller.Modes, data.Modes.Select(x => x.Name).ToArray());
        CollectionAssert.AreEqual(controller.LedNames, data.LedNames.ToArray());

        Assert.HasCount(3, data.Zones);
        Assert.AreEqual("Keys", data.Zones[0].Name);
        Assert.AreEqual(3, data.Zones[0].LedCount);
        Assert.AreEqual(2, data.Zones[0].Matrix!.Height);
        Assert.AreEqual(2, data.Zones[0].Matrix!.Width);
        CollectionAssert.AreEqual(new[] { 0u, 1u, uint.MaxValue, 2u }, data.Zones[0].Matrix!.Indices.ToArray());
        Assert.IsNull(data.Zones[1].Matrix);

        // Segments came with version 4
        Assert.HasCount(version >= 4 ? 2 : 0, data.Zones[2].Segments);
        if (version >= 4)
            Assert.AreEqual(new OpenRGBSegmentData("Right", 1, 2, 2), data.Zones[2].Segments[1]);
    }

    [TestMethod]
    [DataRow(0u)]
    [DataRow(3u)]
    [DataRow(4u)]
    public void ModesKeepTheirDataToBeSentBack(uint version)
    {
        TestController controller = Keyboard();

        OpenRGBControllerData data = OpenRGBControllerData.Parse(controller.Serialize(version), version);

        for (int i = 0; i < controller.Modes.Length; i++)
            CollectionAssert.AreEqual(controller.SerializeMode(i, version), data.Modes[i].Data.ToArray());

        Assert.AreEqual(TestController.FLAG_HAS_PER_LED_COLOR, data.Modes[1].Flags);
    }

    [TestMethod]
    public void TheCurrentColorsAreRead()
    {
        byte[] colors = [.. Enumerable.Range(1, 8 * 4).Select(x => (byte)x)];

        CollectionAssert.AreEqual(colors, OpenRGBControllerData.Parse((Keyboard() with { Colors = colors }).Serialize(4), 4).Colors.ToArray());
    }

    [TestMethod]
    public void TruncatedDataIsRejected()
    {
        byte[] data = Keyboard().Serialize(4);

        for (int length = 0; length < data.Length; length += 7)
            Assert.ThrowsExactly<InvalidDataException>(() => OpenRGBControllerData.Parse(data.AsSpan(0, length), 4));
    }

    [TestMethod]
    public void AMatrixLargerThanTheDataIsRejected()
    {
        TestController controller = Keyboard();
        controller = controller with { Zones = [new TestZone("Keys", 3, [0, 1, 2], 1)] };
        byte[] data = controller.Serialize(4);

        // The height of the matrix follows the type, LED counts and matrix length of the first zone
        int heightOffset = data.AsSpan().IndexOf("Keys\0"u8) + 5 + 16 + 2;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(heightOffset), 0x10000);

        Assert.ThrowsExactly<InvalidDataException>(() => OpenRGBControllerData.Parse(data, 4));
    }

    #endregion
}
