using System;
using System.Diagnostics.Metrics;
using System.Linq;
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

        // the names are public API, dashboards depend on them
        (string, Type, string)[] expected =
        [
            ("rgbnet.frame.duration", typeof(Histogram<double>), "s"),
            ("rgbnet.render.duration", typeof(Histogram<double>), "s"),
            ("rgbnet.render.failures", typeof(Counter<long>), "{failure}"),
            ("rgbnet.frames.skipped", typeof(Counter<long>), "{frame}")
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

    #endregion
}
