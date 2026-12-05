using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Tests;

[TestClass]
public class DisplayFormatTest
{
    #region Tests

    [TestMethod]
    public void NumberTest()
    {
        Assert.AreEqual("12.35", DisplayFormat.Number(12.3456));
        Assert.AreEqual("-1.5", DisplayFormat.Number(-1.5));
        Assert.AreEqual("0", DisplayFormat.Number(-0.001));
    }

    [TestMethod]
    [DataRow(28.575, 19.05, "28.58 mm (1.5u)")]
    [DataRow(19.05, 19.05, "19.05 mm (1u)")]
    [DataRow(23.8125, 19.05, "23.81 mm (1.25u)")]
    [DataRow(-38.1, 19.05, "-38.1 mm (-2u)")]
    [DataRow(10, 19.05, "10 mm")]
    [DataRow(0, 19.05, "0 mm")]
    [DataRow(10, 0, "10 mm")]
    public void LengthTest(double value, double unit, string expected) => Assert.AreEqual(expected, DisplayFormat.Length(value, unit));

    #endregion
}
