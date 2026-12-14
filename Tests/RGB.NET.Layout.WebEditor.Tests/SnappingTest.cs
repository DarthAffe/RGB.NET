using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Tests;

[TestClass]
public class SnappingTest
{
    #region Constants

    private const float UNIT = 19.05f;

    #endregion

    #region Tests

    [TestMethod]
    public void SnapTest()
    {
        Assert.AreEqual(Snapping.Units(0.5, UNIT), Snapping.Snap(10, UNIT, SnapMode.QuarterUnit));
        Assert.AreEqual(Snapping.Units(-0.25, UNIT), Snapping.Snap(-5, UNIT, SnapMode.QuarterUnit));
        Assert.AreEqual(10, Snapping.Snap(10.4, UNIT, SnapMode.Millimeter));
        Assert.AreEqual(12.3456f, Snapping.Snap(12.3456, UNIT, SnapMode.Off));

        // "-0" is written as that
        Assert.IsFalse(float.IsNegative(Snapping.Snap(-0.4, UNIT, SnapMode.Millimeter)));
        Assert.IsFalse(float.IsNegative(Snapping.Snap(-1, UNIT, SnapMode.QuarterUnit)));
    }

    [TestMethod]
    public void CleanTest()
    {
        // Moved by units, the result is exactly what "1.25u" is read as
        float position = Snapping.Units(0.75, UNIT);
        float distance = Snapping.Units(0.5, UNIT);
        Assert.AreEqual(Snapping.Units(1.25, UNIT), Snapping.Clean(position + (double)distance, UNIT));

        // Close to a µm it is that, other values stay
        Assert.AreEqual(10, Snapping.Clean(10.00004, UNIT));
        Assert.AreEqual(10.0004f, Snapping.Clean(10.0004, UNIT));
        Assert.AreEqual(12.3456f, Snapping.Clean(12.3456, UNIT));
        Assert.AreEqual(0, Snapping.Clean(0, UNIT));
    }

    [TestMethod]
    public void StepTest()
    {
        Assert.AreEqual(Snapping.Units(0.25, UNIT), Snapping.GetStep(UNIT, SnapMode.QuarterUnit, false));
        Assert.AreEqual(UNIT, Snapping.GetStep(UNIT, SnapMode.QuarterUnit, true));
        Assert.AreEqual(1, Snapping.GetStep(UNIT, SnapMode.Millimeter, false));
        Assert.AreEqual(10, Snapping.GetStep(UNIT, SnapMode.Millimeter, true));
        Assert.AreEqual(0.1f, Snapping.GetStep(UNIT, SnapMode.Off, false));
        Assert.AreEqual(1, Snapping.GetStep(UNIT, SnapMode.Off, true));
        Assert.AreEqual(Snapping.Units(0.25, UNIT), Snapping.GetMinimumSize(UNIT, SnapMode.QuarterUnit));
    }

    #endregion
}
