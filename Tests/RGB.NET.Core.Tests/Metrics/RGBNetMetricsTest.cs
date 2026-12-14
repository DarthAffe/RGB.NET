using System;
using System.Diagnostics.Metrics;
using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Core.Tests.Metrics;

[TestClass]
public class RGBNetMetricsTest
{
    #region Tests

    [TestMethod]
    public void InstrumentsHaveTheDocumentedNamesKindsAndUnits()
    {
        using TestMeterListener listener = new();

        // The names are public API, dashboards depend on them
        (string, Type, string)[] expected =
        [
            ("rgbnet.frame.duration", typeof(Histogram<double>), "s"),
            ("rgbnet.render.duration", typeof(Histogram<double>), "s"),
            ("rgbnet.render.failures", typeof(Counter<long>), "{failure}"),
            ("rgbnet.frames.skipped", typeof(Counter<long>), "{frame}"),
            ("rgbnet.device.writes", typeof(Counter<long>), "{write}"),
            ("rgbnet.device.write.duration", typeof(Histogram<double>), "s"),
            ("rgbnet.device.write.failures", typeof(Counter<long>), "{failure}"),
            ("rgbnet.device.leds.sent", typeof(Counter<long>), "{led}"),
            ("rgbnet.device.connection.changes", typeof(Counter<long>), "{change}")
        ];

        CollectionAssert.AreEquivalent(expected, listener.Instruments.Select(x => (x.Name, x.GetType(), x.Unit)).ToArray());
    }

    [TestMethod]
    public void DurationsHaveBucketBoundaries()
    {
        using TestMeterListener listener = new();

        foreach (Histogram<double> histogram in listener.Instruments.OfType<Histogram<double>>())
            Assert.IsNotEmpty(histogram.Advice?.HistogramBucketBoundaries ?? [], histogram.Name);
    }

    [TestMethod]
    public void MeterIsNamedRGBNET()
    {
        Assert.AreEqual("RGB.NET", RGBNetMetrics.METER_NAME);
        Assert.AreEqual(RGBNetMetrics.METER_NAME, RGBNetMetrics.METER.Name);
    }

    [TestMethod]
    public void MeterHasThePackageVersion()
    {
        string informationalVersion = typeof(RGBNetMetrics).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;

        Assert.AreEqual(informationalVersion.Split('+')[0], RGBNetMetrics.METER.Version);
    }

    #endregion
}
