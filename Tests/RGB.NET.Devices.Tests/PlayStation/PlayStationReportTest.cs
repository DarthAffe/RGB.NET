using System;
using System.Buffers.Binary;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.PlayStation;

namespace RGB.NET.Devices.Tests.PlayStation;

[TestClass]
public class PlayStationReportTest
{
    #region Constants

    private static readonly Color ORANGE = new(1, 1, 0.5f, 0);

    #endregion

    #region Helper

    private static byte[] DualShock4(PlayStationTransport transport)
    {
        byte[] report = new byte[transport == PlayStationTransport.Bluetooth ? DualShock4UpdateQueue.BLUETOOTH_REPORT_LENGTH : DualShock4UpdateQueue.USB_REPORT_LENGTH];
        DualShock4UpdateQueue.BuildReport(report, transport, ORANGE);
        return report;
    }

    private static byte[] DualSense(PlayStationTransport transport, byte playerLeds, bool setup, byte sequence = 0)
    {
        byte[] report = new byte[transport == PlayStationTransport.Bluetooth ? DualSenseUpdateQueue.BLUETOOTH_REPORT_LENGTH : DualSenseUpdateQueue.USB_REPORT_LENGTH];
        DualSenseUpdateQueue.BuildReport(report, transport, ORANGE, playerLeds, setup, sequence);
        return report;
    }

    private static byte[] Expected(int length, params (int index, byte value)[] values)
    {
        byte[] expected = new byte[length];
        foreach ((int index, byte value) in values)
            expected[index] = value;

        return expected;
    }

    // The CRC is calculated over the output seed 0xA2 and the report without the CRC
    private static void AssertCrc(byte[] report)
    {
        byte[] data = [0xA2, .. report[..^4]];
        Assert.AreEqual(PlayStationCrc32.Compute(data), BinaryPrimitives.ReadUInt32LittleEndian(report.AsSpan(report.Length - 4)));
    }

    #endregion

    #region Tests

    [TestMethod]
    public void TheCrcIsTheStandardCrc32() => Assert.AreEqual(0xCBF43926u, PlayStationCrc32.Compute("123456789"u8));

    [TestMethod]
    public void TheDualShock4UsbReportSetsTheLightbar()
        => CollectionAssert.AreEqual(Expected(32, (0, 0x05), (1, 0x02), (6, 255), (7, 128)), DualShock4(PlayStationTransport.Usb));

    [TestMethod]
    public void TheDualShock4BluetoothReportSetsTheLightbarAndEndsWithTheCrc()
    {
        byte[] report = DualShock4(PlayStationTransport.Bluetooth);

        CollectionAssert.AreEqual(Expected(74, (0, 0x11), (1, 0xC0), (3, 0x02), (8, 255), (9, 128)), report[..74]);
        AssertCrc(report);
    }

    [TestMethod]
    public void TheDualSenseUsbReportSetsTheLightbarAndThePlayerLeds()
        => CollectionAssert.AreEqual(Expected(63, (0, 0x02), (2, 0x14), (44, 0b10101), (45, 255), (46, 128)),
                                     DualSense(PlayStationTransport.Usb, 0b10101, false));

    [TestMethod]
    public void TheFirstDualSenseReportFadesOutTheLightOfTheConnect()
        => CollectionAssert.AreEqual(Expected(63, (0, 0x02), (2, 0x14), (39, 0x02), (42, 0x02), (45, 255), (46, 128)),
                                     DualSense(PlayStationTransport.Usb, 0, true));

    [TestMethod]
    public void TheDualSenseBluetoothReportIsNumberedAndEndsWithTheCrc()
    {
        byte[] report = DualSense(PlayStationTransport.Bluetooth, 0b00001, false, 11);

        CollectionAssert.AreEqual(Expected(74, (0, 0x31), (1, 0xB0), (2, 0x10), (4, 0x14), (46, 0b00001), (47, 255), (48, 128)), report[..74]);
        AssertCrc(report);
    }

    [TestMethod]
    public void TheDualSenseHasFivePlayerLeds() => Assert.AreEqual(0x1F, DualSense(PlayStationTransport.Usb, 0xFF, false)[44]);

    [TestMethod]
    public void TheMappingsAreFrozen()
    {
        Assert.IsTrue(LedMappings.DualShock4.IsFrozen);
        Assert.IsTrue(LedMappings.DualSense.IsFrozen);

        Assert.AreSame(LedMappings.DualShock4, LedMappings.Get(PlayStationControllerType.DualShock4));
        Assert.AreSame(LedMappings.DualSense, LedMappings.Get(PlayStationControllerType.DualSense));
        Assert.AreSame(LedMappings.DualSense, LedMappings.Get(PlayStationControllerType.DualSenseEdge));
    }

    #endregion
}
