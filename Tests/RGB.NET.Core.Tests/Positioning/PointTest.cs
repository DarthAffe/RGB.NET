using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Core.Tests.Positioning;

[TestClass]
public class PointTest
{
    [TestMethod]
    public void EqualsIsExact()
    {
        Point point1 = new(0, 0);
        Point point2 = new(5E-8f, 0);

        Assert.AreNotEqual(point1, point2);
        Assert.IsFalse(point1 == point2);
        Assert.IsTrue(point1.IsCloseTo(point2));
    }

    [TestMethod]
    public void EqualPointsHaveEqualHashCodes()
    {
        Assert.AreEqual(new Point(1.5f, -3), new Point(1.5f, -3));
        Assert.AreEqual(new Point(1.5f, -3).GetHashCode(), new Point(1.5f, -3).GetHashCode());

        Assert.AreEqual(new Point(0, 0), new Point(-0f, -0f));
        Assert.AreEqual(new Point(0, 0).GetHashCode(), new Point(-0f, -0f).GetHashCode());
    }

    [TestMethod]
    public void NaNEqualsNaN()
    {
        Assert.IsTrue(new Point(float.NaN, float.NaN) == new Point(float.NaN, float.NaN));
        Assert.AreEqual(new Point(float.NaN, float.NaN).GetHashCode(), new Point(float.NaN, float.NaN).GetHashCode());
    }

    [TestMethod]
    public void DivideByZeroFollowsFloatRules()
    {
        Point result = new Point(1, 0) / new Point(0, 0);

        Assert.AreEqual(float.PositiveInfinity, result.X);
        Assert.IsTrue(float.IsNaN(result.Y));
    }

    [TestMethod]
    public void WorksAsDictionaryKey()
    {
        HashSet<Point> points = [new Point(1, 2), new Point(1, 2), new Point(2, 1)];

        Assert.HasCount(2, points);
        Assert.Contains(new Point(1, 2), points);
    }

    [TestMethod]
    public void IsCloseToRespectsTolerance()
    {
        Point point = new(10, 20);

        Assert.IsTrue(point.IsCloseTo(new Point(10.4f, 19.6f), 0.5f));
        Assert.IsFalse(point.IsCloseTo(new Point(10.6f, 20), 0.5f));
        Assert.IsTrue(point.IsCloseTo(point, 0));
    }

    [TestMethod]
    public void ToStringTest() => Assert.AreEqual("[X: 100, Y: 20]", new Point(100, 20).ToString());

    [TestMethod]
    public void RotateAroundZero()
    {
        Assert.IsTrue(new Point(1, 0).Rotate(90).IsCloseTo(new Point(0, 1), 1E-6f));
        Assert.IsTrue(new Point(1, 1).Rotate(90).IsCloseTo(new Point(-1, 1), 1E-6f));
        Assert.IsTrue(new Point(3, 4).Rotate(180).IsCloseTo(new Point(-3, -4), 1E-5f));
    }

    [TestMethod]
    public void RotateAroundOrigin()
    {
        Point rotated = new Point(2, 1).Rotate(90, new Point(1, 1));

        Assert.IsTrue(rotated.IsCloseTo(new Point(1, 2), 1E-6f));
    }
}
