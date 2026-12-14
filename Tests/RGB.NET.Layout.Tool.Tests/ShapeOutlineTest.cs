using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Layout.Authoring.Shapes;

namespace RGB.NET.Layout.Tool.Tests;

[TestClass]
public class ShapeOutlineTest
{
    #region Tests

    [TestMethod]
    [DataRow("M0,0 L1,0 L1,1 Z", "M0,0 L1,0 L1,1 Z")]
    [DataRow("M0,0 H1 V1 h-1 v-1 Z", "M0,0 L1,0 L1,1 L0,1 Z")]
    [DataRow("m0.25,0.25 l0.5,0 l0,0.5 h-0.5 z m0.5,0.5 v0.1 h0.1 z", "M0.25,0.25 L0.75,0.25 L0.75,0.75 L0.25,0.75 Z M0.75,0.75 L0.75,0.85 L0.85,0.85 Z")]
    [DataRow("M0,0 C0,1 1,1 1,0 Z", "M0,0 C0,1 1,1 1,0 Z")]
    [DataRow("M0,0 C0,1 1,1 1,0 S2,-1 2,0 Z", "M0,0 C0,1 1,1 1,0 C1,-1 2,-1 2,0 Z")]
    [DataRow("M0,0 Q0.75,1.5 1.5,0 Z", "M0,0 C0.5,1 1,1 1.5,0 Z")]
    [DataRow("M0,0 C0,1 1,1 1,0 C1,-1 0,-1 0,0 Z", "M0,0 C0,1 1,1 1,0 C1,-1 0,-1 0,0 Z")]
    [DataRow("M0.123456,-0.00001 L1,1 L0,1 Z", "M0.1235,0 L1,1 L0,1 Z")]
    public void WriteTest(string data, string expected)
    {
        ShapeOutline outline = ShapeOutline.Parse(data);

        Assert.AreEqual(expected, outline.ToString());
        Assert.AreEqual(expected, ShapeOutline.Parse(expected).ToString());
    }

    [TestMethod]
    [DataRow("M0,0 L1,0 L1,1 Z")]
    [DataRow("M 0,0 L0.15,1 0.85,1 L 1,0 Z")]
    [DataRow("M 0.43535,0.91509 c -0.083,-0.013 -0.1809,-0.0541 -0.24123,-0.11683 z")]
    [DataRow("M0,0 Q0.5,1 1,0 T 2,0 Z")]
    [DataRow("M0,0 C0,1 1,1 1,0 S 2,-1 2,0 z")]
    [DataRow("M0.5,0 A0.5,0.5 0 1,1 0.5,1 A0.5,0.5 0 1 1 0.5,0 Z")]
    [DataRow("M0,0 a.5.5 0 111 0z")]
    [DataRow("M1,0 L0,0 L0,1 L1,1z M1,0.23 L0.9,0.17 L0.7,0.1 L1,0z")]
    public void RoundTripTest(string data)
    {
        ShapeOutline outline = ShapeOutline.Parse(data);
        ShapeOutline written = ShapeOutline.Parse(outline.ToString());

        Assert.HasCount(outline.Figures.Length, written.Figures);
        ImmutableArray<ImmutableArray<ShapePoint>> expected = outline.Flatten(16);
        ImmutableArray<ImmutableArray<ShapePoint>> actual = written.Flatten(16);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.HasCount(expected[i].Length, actual[i]);
            for (int j = 0; j < expected[i].Length; j++)
                Assert.IsLessThan(0.0001, expected[i][j].DistanceTo(actual[i][j]), $"Point {j} of figure {i}");
        }
    }

    [TestMethod]
    public void QuadraticTest()
    {
        ShapeFigure figure = ShapeOutline.Parse("M0,0 Q0.5,1 1,0 Z").Figures.Single();
        ShapeSegment curve = figure.Segments[0];

        Assert.IsTrue(curve.IsCurve);
        for (double t = 0; t <= 1; t += 0.125)
        {
            // The quadratic curve itself
            double u = 1 - t;
            ShapePoint expected = new((2 * u * t * 0.5) + (t * t), 2 * u * t);
            Assert.IsLessThan(1e-12, curve.PointAt(figure.Start, t).DistanceTo(expected));
        }
    }

    [TestMethod]
    public void ArcTest()
    {
        ShapeFigure circle = ShapeOutline.Parse("M0.5,0 A0.5,0.5 0 1,1 0.5,1 A0.5,0.5 0 1,1 0.5,0 Z").Figures.Single();

        // A quarter is one curve
        Assert.HasCount(4, circle.Segments);
        Assert.IsTrue(circle.Segments.All(x => x.IsCurve));

        ShapePoint center = new(0.5, 0.5);
        foreach (ShapePoint point in circle.Flatten(64))
            Assert.AreEqual(0.5, point.DistanceTo(center), 0.0005);

        // Rotated and stretched, the end is exact
        ShapeFigure ellipse = ShapeOutline.Parse("M0,0 A2,1 30 0,1 2,1 Z").Figures.Single();
        Assert.AreEqual(new ShapePoint(2, 1), ellipse.Segments.Last(x => x.IsCurve).End);
    }

    [TestMethod]
    public void BoundsTest()
    {
        // The curve bulges up to -0.5
        ShapeBounds bounds = ShapeOutline.Parse("M0,1 C0,-1 1,-1 1,1 Z").Bounds;
        Assert.AreEqual(0, bounds.X, 1e-12);
        Assert.AreEqual(-0.5, bounds.Y, 1e-12);
        Assert.AreEqual(1, bounds.Width, 1e-12);
        Assert.AreEqual(1.5, bounds.Height, 1e-12);

        ShapeBounds ellipse = ShapeOutline.Ellipse.Bounds;
        Assert.AreEqual(0, ellipse.X, 1e-12);
        Assert.AreEqual(0, ellipse.Y, 1e-12);
        Assert.AreEqual(1, ellipse.Width, 1e-12);
        Assert.AreEqual(1, ellipse.Height, 1e-12);

        Assert.AreEqual(default, new ShapeOutline([]).Bounds);
    }

    [TestMethod]
    public void AreaTest()
    {
        Assert.AreEqual(1, ShapeOutline.Rectangle.Figures[0].Area, 1e-12);
        Assert.AreEqual(Math.PI / 4, ShapeOutline.Ellipse.Figures[0].Area, 0.001);

        // Counterclockwise on the screen is negative
        Assert.AreEqual(-0.5, ShapeOutline.Parse("M0,0 L0,1 L1,1 Z").Figures[0].Area, 1e-12);

        // Exact for curves, the area under the curve is 18 times the integral of t² (1 - t)², 0.6
        Assert.AreEqual(-0.6, ShapeOutline.Parse("M0,0 C0,1 1,1 1,0 Z").Figures[0].Area, 1e-12);
    }

    [TestMethod]
    public void FitToBoundsTest()
    {
        ShapeOutline outline = ShapeOutline.Parse("M10.004,5 L20,5 C20,7 19,8.996 15,8.996 L10.004,8.996 Z");
        ShapeFit fit = outline.FitToBounds();

        Assert.IsNotNull(fit);
        Assert.AreEqual(new ShapeBounds(10, 5, 10, 4), fit.Box);

        // Back in mm it is the same outline
        ShapeOutline back = fit.Path.Transform(fit.Box.Width, fit.Box.Height, fit.Box.X, fit.Box.Y);
        ImmutableArray<ShapePoint> expected = outline.Figures[0].Flatten(16);
        ImmutableArray<ShapePoint> actual = back.Figures[0].Flatten(16);
        for (int i = 0; i < expected.Length; i++)
            Assert.IsLessThan(1e-9, expected[i].DistanceTo(actual[i]));

        Assert.AreEqual("M0.0004,0 L1,0 C1,0.5 0.9,0.999 0.5,0.999 L0.0004,0.999 Z", fit.Path.ToString());

        // A float sum just below a hundredth stays on it
        Assert.AreEqual(new ShapeBounds(12.3, 0, 1, 1), ShapeOutline.Parse("M12.299999999999,0 L13.3,0 L13.3,1 Z").FitToBounds().Box);

        Assert.IsNull(ShapeOutline.Parse("M0,0 L1,0 L2,0 Z").FitToBounds());
    }

    [TestMethod]
    public void SplitTest()
    {
        ShapeFigure figure = ShapeOutline.Parse("M0,0 C0,1 1,1 1,0 Z").Figures[0];
        ShapePoint start = figure.Start;
        ShapeSegment curve = figure.Segments[0];

        (ShapeSegment first, ShapeSegment second) = curve.Split(start, 0.3);
        Assert.IsLessThan(1e-12, first.End.DistanceTo(curve.PointAt(start, 0.3)));
        Assert.IsLessThan(1e-12, first.PointAt(start, 0.5).DistanceTo(curve.PointAt(start, 0.15)));
        Assert.IsLessThan(1e-12, second.PointAt(first.End, 0.5).DistanceTo(curve.PointAt(start, 0.65)));

        ShapeSegment part = curve.Part(start, 0.2, 0.6);
        ShapePoint partStart = curve.PointAt(start, 0.2);
        Assert.IsLessThan(1e-12, part.End.DistanceTo(curve.PointAt(start, 0.6)));
        Assert.IsLessThan(1e-12, part.PointAt(partStart, 0.5).DistanceTo(curve.PointAt(start, 0.4)));

        ShapeSegment line = ShapeSegment.Line(new ShapePoint(2, 0));
        Assert.AreEqual(new ShapePoint(1.5, 0), line.Part(new ShapePoint(0, 0), 0.25, 0.75).End);
    }

    [TestMethod]
    public void InvalidTest()
    {
        Assert.IsFalse(ShapeOutline.TryParse("M0,0 L1", out ShapeOutline outline, out string error));
        Assert.IsNull(outline);
        Assert.Contains("'L' at position 6 needs 2 numbers", error);

        Assert.ThrowsExactly<FormatException>(() => ShapeOutline.Parse("L0,0"));
    }

    [TestMethod]
    public void WithoutAreaTest()
    {
        // A line alone is no figure
        Assert.IsEmpty(ShapeOutline.Parse("M0,0 L1,1 Z").Figures);
        Assert.IsEmpty(ShapeOutline.Parse("M0,0 M1,1").Figures);
        Assert.HasCount(1, ShapeOutline.Parse("M0,0 L1,1 Z M0,0 L1,0 L1,1 Z").Figures);
    }

    #endregion
}
