using System;
using HidSharp.Reports;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.HID.Tests;

[TestClass]
public class HidLampArrayTest
{
    #region Tests

    [TestMethod]
    public void FindsTheAttributesReport()
    {
        Report report = HidLampArray.FindAttributesReport(new ReportDescriptor(TestLampArray.Descriptor));

        Assert.IsNotNull(report);
        Assert.AreEqual(TestLampArray.REPORT_ID, report.ReportID);
        Assert.AreEqual(23, report.Length);
    }

    [TestMethod]
    public void ParsesAllAttributes()
    {
        Report report = HidLampArray.FindAttributesReport(new ReportDescriptor(TestLampArray.Descriptor));

        HidLampArrayAttributes attributes = HidLampArray.ParseAttributes(report, TestLampArray.Attributes(LampArrayKind.Mouse, 7, 60_000, 120_000, 40_000, 2_000));

        Assert.AreEqual(new HidLampArrayAttributes(LampArrayKind.Mouse, 7, 60_000, 120_000, 40_000, TimeSpan.FromMilliseconds(2)), attributes);
    }

    [TestMethod]
    public void ReadsTheAttributesFromTheDevice()
    {
        TestHidDevice device = TestLampArray.Device(0x1234, 0x0001, "a", LampArrayKind.Keyboard);

        Assert.IsTrue(HidLampArray.HasLampArray(device));
        Assert.AreEqual(0, device.OpenCount);

        HidLampArrayAttributes attributes = HidLampArray.ReadAttributes(device);

        Assert.AreEqual(LampArrayKind.Keyboard, attributes.Kind);
        Assert.AreEqual(12, attributes.LampCount);
        Assert.AreEqual(1, device.OpenCount);
    }

    [TestMethod]
    public void TheBufferFitsTheLongestFeatureReport()
    {
        // Like a LampArray with its update reports, which are longer than the attributes
        TestHidDevice device = new(0x1234, 0x0001, "a", reportDescriptor: TestLampArray.Descriptor, feature: TestLampArray.Attributes(LampArrayKind.Keyboard, 7),
                                   maxFeatureReportLength: 100);

        HidLampArrayAttributes attributes = HidLampArray.ReadAttributes(device);

        Assert.AreEqual(LampArrayKind.Keyboard, attributes.Kind);
        Assert.AreEqual(7, attributes.LampCount);
    }

    [TestMethod]
    public void UnknownKindsAreKept() => Assert.AreEqual((LampArrayKind)99, HidLampArray.ReadAttributes(TestLampArray.Device(0x1234, 0x0001, "a", (LampArrayKind)99)).Kind);

    [TestMethod]
    public void DevicesWithoutLampArrayHaveNone()
    {
        // A keyboard collection: Usage Page (Generic Desktop), Usage (Keyboard), Collection (Application), End Collection
        TestHidDevice keyboard = new(0x1234, 0x0001, "a", reportDescriptor: [0x05, 0x01, 0x09, 0x06, 0xA1, 0x01, 0xC0]);

        Assert.IsFalse(HidLampArray.HasLampArray(keyboard));
        Assert.IsFalse(HidLampArray.HasLampArray(new TestHidDevice(0x1234, 0x0002, "b")));
        Assert.ThrowsExactly<NotSupportedException>(() => HidLampArray.ReadAttributes(keyboard));
    }

    [TestMethod]
    public void BrokenDescriptorsHaveNoLampArray()
        => Assert.IsFalse(HidLampArray.HasLampArray(new TestHidDevice(0x1234, 0x0001, "a", reportDescriptor: [0xA1, 0x01, 0xA1])));

    #endregion
}
