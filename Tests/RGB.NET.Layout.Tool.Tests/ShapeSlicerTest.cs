using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Layout.Authoring.Shapes;

namespace RGB.NET.Layout.Tool.Tests;

[TestClass]
public class ShapeSlicerTest
{
    #region Constants

    private const string SQUARE = "M0,0 L10,0 L10,10 L0,10 Z";

    // A light bar like on a mouse, curved at the top and the bottom
    private const string BAND = "M0,0 C30,20 70,20 100,0 L100,10 C70,30 30,30 0,10 Z";

    #endregion

    #region Tests

    [TestMethod]
    public void RectangleTest()
    {
        ImmutableArray<ShapeOutline> pieces = Slice("M0,0 L10,0 L10,5 L0,5 Z", out string error, ((4, -1), (4, 6)));

        Assert.IsNull(error);
        CollectionAssert.AreEquivalent(new[] { new ShapeBounds(0, 0, 4, 5), new ShapeBounds(4, 0, 6, 5) }, pieces.Select(x => x.FitToBounds().Box).ToArray());
        Assert.IsTrue(pieces.All(x => x.Figures[0].Segments.Length == 4));
    }

    [TestMethod]
    public void CurvedBandTest()
    {
        ShapeOutline band = ShapeOutline.Parse(BAND);
        ImmutableArray<ShapeOutline> pieces = Slice(BAND, out string error, [.. Enumerable.Range(1, 7).Select(i => ((12.5 * i, -5.0), (12.5 * i, 40.0)))]);

        Assert.IsNull(error);
        Assert.HasCount(8, pieces);
        Assert.AreEqual(band.Figures[0].Area, pieces.Sum(x => x.Figures[0].Area), 1e-6);

        // The pieces keep the curves and the direction of the outline
        Assert.IsTrue(pieces.All(x => x.Figures[0].Segments.Count(segment => segment.IsCurve) == 2));
        Assert.IsTrue(pieces.All(x => x.Figures[0].Area > 0));

        // Each piece is between two cuts
        double[] lefts = [.. pieces.Select(x => x.Bounds.X).Order()];
        for (int i = 0; i < 8; i++)
            Assert.AreEqual(12.5 * i, lefts[i], 1e-9);
    }

    [TestMethod]
    public void ConcaveTest()
    {
        // An arch, the cut goes through both legs
        ImmutableArray<ShapeOutline> pieces = Slice("M0,0 L10,0 L10,10 L7,10 L7,3 L3,3 L3,10 L0,10 Z", out string error, ((-1, 6), (11, 6)));

        Assert.IsNull(error);
        CollectionAssert.AreEquivalent(new[] { 48.0, 12, 12 }, pieces.Select(x => Math.Round(x.Figures[0].Area, 9)).ToArray());
    }

    [TestMethod]
    public void SeveralCutsTest()
    {
        ImmutableArray<ShapeOutline> pieces = Slice(SQUARE, out string error, ((5, -1), (5, 11)), ((-1, 5), (11, 5)));

        Assert.IsNull(error);
        Assert.HasCount(4, pieces);
        Assert.IsTrue(pieces.All(x => Math.Abs(x.Figures[0].Area - 25) < 1e-9));
    }

    [TestMethod]
    public void CornerTest()
    {
        // Through two corners
        ImmutableArray<ShapeOutline> pieces = Slice(SQUARE, out string error, ((-1, -1), (11, 11)));

        Assert.IsNull(error);
        Assert.HasCount(2, pieces);
        Assert.IsTrue(pieces.All(x => Math.Abs(x.Figures[0].Area - 50) < 1e-9));
        Assert.IsTrue(pieces.All(x => x.Figures[0].Segments.Length == 3));
    }

    [TestMethod]
    public void TouchTest()
    {
        // Touching the top corner of a diamond is no cut, from either side
        Slice("M5,0 L10,5 L5,10 L0,5 Z", out string error, ((-1, 0), (11, 0)));
        Assert.AreEqual("Cut 1 does not cross the shape.", error);

        Slice("M5,0 L10,5 L5,10 L0,5 Z", out error, ((11, 0), (-1, 0)));
        Assert.AreEqual("Cut 1 does not cross the shape.", error);

        // Along an edge
        Slice(SQUARE, out error, ((-1, 0), (11, 0)));
        Assert.AreEqual("Cut 1 does not cross the shape.", error);
    }

    [TestMethod]
    public void ErrorTest()
    {
        Slice(SQUARE, out string error, ((5, 5), (5, 20)));
        Assert.AreEqual("Cut 1 has to start and end outside the shape.", error);

        // Both ends inside, in the middle
        Slice(SQUARE, out error, ((2, 5), (8, 5)));
        Assert.AreEqual("Cut 1 has to start and end outside the shape.", error);

        Slice(SQUARE, out error, ((5, -1), (5, 11)), ((20, 0), (20, 10)));
        Assert.AreEqual("Cut 2 does not cross the shape.", error);

        Slice(SQUARE, out error, ((5, 5), (5, 5)));
        Assert.AreEqual("Cut 1 has no length.", error);

        Slice("M0,0 L10,0 L10,10 L0,10 Z M2,2 L8,2 L8,8 L2,8 Z", out error, ((5, -1), (5, 11)));
        Assert.Contains("holes or several parts", error);
    }

    [TestMethod]
    public void NoCutsTest()
    {
        ImmutableArray<ShapeOutline> pieces = Slice(BAND, out string error);

        Assert.IsNull(error);
        Assert.AreEqual(BAND, pieces.Single().ToString());
    }

    #endregion

    #region Methods

    private static ImmutableArray<ShapeOutline> Slice(string data, out string error, params ((double X, double Y) A, (double X, double Y) B)[] cuts)
        => ShapeSlicer.Slice(ShapeOutline.Parse(data), [.. cuts.Select(x => (new ShapePoint(x.A.X, x.A.Y), new ShapePoint(x.B.X, x.B.Y)))], out error);

    #endregion
}
