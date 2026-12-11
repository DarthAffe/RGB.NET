using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Core.Tests.Misc;

[TestClass]
public class FloatExtensionsTest
{
    [TestMethod]
    [DataRow(0f, 0f)]
    [DataRow(123.5f, 123.5f)]
    [DataRow(360f, 0f)]
    [DataRow(370f, 10f)]
    [DataRow(-10f, 350f)]
    [DataRow(1090f, 10f)]
    [DataRow(-1070f, 10f)]
    public void WrapTest(float value, float expected) => Assert.AreEqual(expected, value.Wrap(0, 360), 1E-4f);

    [TestMethod]
    public void WrapKeepsValuesInRangeExact() => Assert.AreEqual(359.99997f, 359.99997f.Wrap(0, 360));

    [TestMethod]
    public void WrapWithOffsetRange() => Assert.AreEqual(170f, (-190f).Wrap(-180, 180), 1E-4f);

    [TestMethod]
    [DataRow(-0.00001f)]
    [DataRow(-1E-30f)]
    [DataRow(719.99997f)]
    [DataRow(-359.99997f)]
    public void WrapNeverReturnsMax(float value)
    {
        float wrapped = value.Wrap(0, 360);
        Assert.IsTrue((wrapped >= 0) && (wrapped < 360), $"{value} was wrapped to {wrapped}");
    }

    [TestMethod]
    [DataRow(1E10f)]
    [DataRow(-1E10f)]
    [DataRow(float.MaxValue)]
    public void WrapLargeValuesStayInRange(float value)
    {
        float wrapped = value.Wrap(0, 360);
        Assert.IsTrue((wrapped >= 0) && (wrapped < 360), $"{value} was wrapped to {wrapped}");
    }

    [TestMethod]
    [DataRow(float.NaN)]
    [DataRow(float.PositiveInfinity)]
    [DataRow(float.NegativeInfinity)]
    public void WrapNonFiniteIsNaN(float value) => Assert.IsTrue(float.IsNaN(value.Wrap(0, 360)));

    [TestMethod]
    [DataRow(-1f, 0f)]
    [DataRow(0.5f, 0.5f)]
    [DataRow(2f, 1f)]
    [DataRow(float.NaN, 0f)]
    [DataRow(float.NegativeInfinity, 0f)]
    [DataRow(float.PositiveInfinity, 1f)]
    public void ClampTest(float value, float expected) => Assert.AreEqual(expected, value.Clamp(0, 1));
}
