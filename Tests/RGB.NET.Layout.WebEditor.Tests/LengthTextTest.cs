using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Tests;

[TestClass]
public class LengthTextTest
{
    #region Constants

    private const float UNIT = 19.05f;

    #endregion

    #region Tests

    [TestMethod]
    [DataRow("12.5", 12.5, false)]
    [DataRow(" 12.5 mm ", 12.5, false)]
    [DataRow("1.5u", 1.5, true)]
    [DataRow("1,5 U", 1.5, true)]
    [DataRow("-0.25u", -0.25, true)]
    [DataRow("7", 7.0, false)]
    public void ParseTest(string text, double value, bool isUnits)
    {
        Assert.IsTrue(LengthText.TryParse(text, out double parsed, out bool parsedIsUnits));
        Assert.AreEqual(value, parsed);
        Assert.AreEqual(isUnits, parsedIsUnits);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("u")]
    [DataRow("abc")]
    [DataRow("1e3")]
    [DataRow("1,000.5")]
    public void ParseInvalidTest(string text) => Assert.IsFalse(LengthText.TryParse(text, out _, out _));

    [TestMethod]
    public void ResolveTest()
    {
        // Exactly like a layout reads it
        Assert.IsTrue(LengthText.TryParse("1.5u", UNIT, out float value));
        Assert.AreEqual((float)((double)1.5f * UNIT), value);

        Assert.IsTrue(LengthText.TryParse("12.3", UNIT, out value));
        Assert.AreEqual(12.3f, value);
    }

    [TestMethod]
    public void FormatTest()
    {
        Assert.AreEqual("1.5u", LengthText.Format(Snapping.Units(1.5, UNIT), UNIT));
        Assert.AreEqual("-0.5u", LengthText.Format(Snapping.Units(-0.5, UNIT), UNIT));
        Assert.AreEqual("10", LengthText.Format(10, UNIT));
        Assert.AreEqual("28.58", LengthText.Format(28.58f, UNIT));
        Assert.AreEqual("0", LengthText.Format(0, UNIT));
        Assert.AreEqual("19.05", LengthText.Format(19.05f, 0));
    }

    [TestMethod]
    public void ToJsonTest()
    {
        Assert.AreEqual("\"1.5u\"", LengthText.ToJson(1.5, true));
        Assert.AreEqual("-12.5", LengthText.ToJson(-12.5, false));
    }

    #endregion
}
