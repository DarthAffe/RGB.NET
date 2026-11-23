using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Core.Tests.Positioning;

[TestClass]
public class SizeTest
{
    [TestMethod]
    public void SquareConstructor()
    {
        Size size = new(5);

        Assert.AreEqual(5, size.Width);
        Assert.AreEqual(5, size.Height);
    }

    [TestMethod]
    public void EqualsIsExact()
    {
        Size size1 = new(0, 1);
        Size size2 = new(5E-8f, 1);

        Assert.AreNotEqual(size1, size2);
        Assert.IsTrue(size1.IsCloseTo(size2));
    }

    [TestMethod]
    public void EqualSizesHaveEqualHashCodes()
    {
        Assert.AreEqual(new Size(10, 20), new Size(10, 20));
        Assert.AreEqual(new Size(10, 20).GetHashCode(), new Size(10, 20).GetHashCode());
    }

    [TestMethod]
    public void IsCloseToRespectsTolerance()
    {
        Size size = new(10, 20);

        Assert.IsTrue(size.IsCloseTo(new Size(10.1f, 19.9f), 0.2f));
        Assert.IsFalse(size.IsCloseTo(new Size(10, 20.3f), 0.2f));
    }

    [TestMethod]
    public void DefaultIsEmpty() => Assert.AreEqual(new Size(0, 0), default(Size));

    [TestMethod]
    public void DivideByZeroFollowsFloatRules()
    {
        Assert.AreEqual(new Size(float.PositiveInfinity, float.NegativeInfinity), new Size(1, -1) / 0);
        Assert.AreEqual(new Size(float.PositiveInfinity, 2), new Size(1, 4) / new Size(0, 2));
    }

    [TestMethod]
    public void Deconstruct()
    {
        (float width, float height) = new Size(3, 4);

        Assert.AreEqual(3, width);
        Assert.AreEqual(4, height);
    }

    [TestMethod]
    public void ToStringTest() => Assert.AreEqual("[Width: 100, Height: 20]", new Size(100, 20).ToString());
}
