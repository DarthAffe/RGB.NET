using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Core.Tests.Positioning;

[TestClass]
public class RectangleTest
{
    [TestMethod]
    public void Center()
    {
        Rectangle rectangle = new(10, 20, 30, 40);

        Assert.AreEqual(new Point(25, 40), rectangle.Center);
    }

    [TestMethod]
    public void EqualsIsExact()
    {
        Rectangle rectangle1 = new(0, 0, 10, 10);
        Rectangle rectangle2 = new(5E-8f, 0, 10, 10);

        Assert.AreNotEqual(rectangle1, rectangle2);
        Assert.IsTrue(rectangle1.IsCloseTo(rectangle2));
    }

    [TestMethod]
    public void EqualRectanglesHaveEqualHashCodes()
    {
        Assert.AreEqual(new Rectangle(1, 2, 3, 4), new Rectangle(new Point(1, 2), new Size(3, 4)));
        Assert.AreEqual(new Rectangle(1, 2, 3, 4).GetHashCode(), new Rectangle(new Point(1, 2), new Size(3, 4)).GetHashCode());
    }

    [TestMethod]
    public void With()
    {
        Rectangle rectangle = new Rectangle(1, 2, 3, 4) with { Location = new Point(5, 6) };

        Assert.AreEqual(new Rectangle(5, 6, 3, 4), rectangle);
        Assert.AreEqual(new Point(6.5f, 8), rectangle.Center);
    }

    [TestMethod]
    public void BoundsOfRectangles()
    {
        Rectangle bounds = new(new Rectangle(10, 10, 5, 5), new Rectangle(-5, 2, 3, 3));

        Assert.AreEqual(new Rectangle(-5, 2, 20, 13), bounds);
    }

    [TestMethod]
    public void BoundsOfPoints()
    {
        Rectangle bounds = new(new Point(3, 8), new Point(-1, 2), new Point(5, 4));

        Assert.AreEqual(new Rectangle(-1, 2, 6, 6), bounds);
    }

    [TestMethod]
    public void BoundsOfNothing() => Assert.AreEqual(new Rectangle(0, 0, 0, 0), new Rectangle(System.Array.Empty<Rectangle>()));

    [TestMethod]
    public void BoundsOfEnumerablesMatchSpans()
    {
        Rectangle[] rectangles = [new Rectangle(10, 10, 5, 5), new Rectangle(-5, 2, 3, 3)];
        Point[] points = [new Point(3, 8), new Point(-1, 2), new Point(5, 4)];

        Assert.AreEqual(new Rectangle(rectangles), new Rectangle(new List<Rectangle>(rectangles)));
        Assert.AreEqual(new Rectangle(points), new Rectangle(new List<Point>(points)));
        Assert.AreEqual(new Rectangle(0, 0, 0, 0), new Rectangle(new List<Point>()));
    }

    [TestMethod]
    public void NormalizeWithZeroOrigin()
    {
        Rectangle normalized = new Rectangle(5, 10, 5, 10).NormalizeTo(new Rectangle(0, 0, 10, 20));

        Assert.AreEqual(new Rectangle(0.5f, 0.5f, 0.5f, 0.5f), normalized);
    }

    [TestMethod]
    public void NormalizeWithOffsetOrigin()
    {
        Rectangle normalized = new Rectangle(15, 30, 5, 10).NormalizeTo(new Rectangle(10, 20, 10, 20));

        Assert.AreEqual(new Rectangle(0.5f, 0.5f, 0.5f, 0.5f), normalized);
    }

    [TestMethod]
    public void ToStringTest()
        => Assert.AreEqual("[Location: [X: 1, Y: 2], Size: [Width: 3, Height: 4]]", new Rectangle(1, 2, 3, 4).ToString());
}
