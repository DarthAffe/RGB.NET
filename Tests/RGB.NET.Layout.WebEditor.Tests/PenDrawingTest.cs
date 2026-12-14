using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Layout.Authoring.Shapes;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Tests;

[TestClass]
public class PenDrawingTest
{
    #region Helper

    private static PenDrawing Draw(params (double X, double Y)[] points)
    {
        PenDrawing pen = new();
        foreach ((double x, double y) in points)
            pen.Add(new ShapePoint(x, y));

        return pen;
    }

    #endregion

    #region Tests

    [TestMethod]
    public void CornersTest()
    {
        PenDrawing pen = Draw((10, 10), (30, 10), (30, 20));
        Assert.IsTrue(pen.CanClose);
        Assert.IsFalse(pen.IsClosed);

        ShapeOutline outline = pen.ToOutline();
        Assert.AreEqual("M10,10 L30,10 L30,20 Z", outline.ToString());

        Assert.IsTrue(pen.Close());
        pen.Id = " Mouse1 ";
        LedLayout led = pen.CreateLed(out string error);
        Assert.IsNull(error);
        Assert.AreEqual("Mouse1", led.Id);
        Assert.AreEqual(new Rectangle(10, 10, 20, 10), new Rectangle(led.X, led.Y, led.Width, led.Height));
        Assert.AreEqual(Shape.Custom, led.Shape);
        Assert.AreEqual("M0,0 L1,0 L1,1 Z", led.ShapeData);

        // Closed nothing is added
        pen.Add(new ShapePoint(0, 0));
        Assert.HasCount(3, pen.Nodes);
    }

    [TestMethod]
    public void SmoothTest()
    {
        PenDrawing pen = Draw((0, 0), (10, 0));
        pen.SetHandle(new ShapePoint(12, 2));
        Assert.AreEqual(new PenNode(new ShapePoint(10, 0), new ShapePoint(8, -2), new ShapePoint(12, 2)), pen.Nodes[^1]);
        pen.Add(new ShapePoint(10, 10));

        // The curves go into and out of the smooth point, the line back is straight
        ShapeFigure figure = pen.ToOutline().Figures.Single();
        Assert.AreEqual(ShapeSegment.Curve(new ShapePoint(0, 0), new ShapePoint(8, -2), new ShapePoint(10, 0)), figure.Segments[0]);
        Assert.AreEqual(ShapeSegment.Curve(new ShapePoint(12, 2), new ShapePoint(10, 10), new ShapePoint(10, 10)), figure.Segments[1]);
        Assert.AreEqual(ShapeSegment.Line(new ShapePoint(0, 0)), figure.Segments[2]);
        Assert.IsTrue(PathEditor.IsSmooth(figure, 0));

        // A handle on the point is a corner again
        pen.SetHandle(new ShapePoint(10, 10));
        Assert.AreEqual(new PenNode(new ShapePoint(10, 10)), pen.Nodes[^1]);
    }

    [TestMethod]
    public void CloseTest()
    {
        PenDrawing pen = Draw((0, 0), (10, 0));
        Assert.IsFalse(pen.IsOnStart(0, 0, 1));
        Assert.IsFalse(pen.Close());
        Assert.IsNull(pen.ToOutline());

        pen.Add(new ShapePoint(10, 10));
        Assert.IsTrue(pen.IsOnStart(0.5, 0.5, 1));
        Assert.IsFalse(pen.IsOnStart(2, 0, 1));

        Assert.IsTrue(pen.Close());
        Assert.IsFalse(pen.IsOnStart(0, 0, 1));
    }

    [TestMethod]
    public void RemoveLastTest()
    {
        PenDrawing pen = Draw((0, 0), (10, 0), (10, 10));
        pen.Close();
        pen.Id = "Mouse1";

        // Opened again first, then the points go
        pen.RemoveLast();
        Assert.IsFalse(pen.IsClosed);
        Assert.HasCount(3, pen.Nodes);

        pen.RemoveLast();
        Assert.HasCount(2, pen.Nodes);

        pen.Clear();
        Assert.IsEmpty(pen.Nodes);
        Assert.AreEqual("Mouse1", pen.Id);

        pen.RemoveLast();
        Assert.IsEmpty(pen.Nodes);
    }

    [TestMethod]
    public void ErrorTest()
    {
        PenDrawing pen = Draw((0, 0), (10, 0), (10, 10));
        Assert.IsNull(pen.CreateLed(out string error));
        Assert.AreEqual("Enter the id of the LED.", error);

        pen.Id = "Mouse1";
        Assert.IsNull(pen.CreateLed(out error));
        Assert.AreEqual("Close the shape first, click its first point or press Enter.", error);

        PenDrawing line = Draw((0, 0), (5, 0), (10, 0));
        line.Id = "Mouse1";
        line.Close();
        Assert.IsNull(line.CreateLed(out error));
        Assert.AreEqual("The shape has no width or no height.", error);
    }

    [TestMethod]
    public void PreviewTest()
    {
        PenDrawing pen = new();
        Assert.IsNull(pen.ToPreviewData());

        pen.Add(new ShapePoint(0, 0));
        pen.Add(new ShapePoint(10, 0));
        Assert.AreEqual("M0,0 L10,0", pen.ToPreviewData());

        // A line to where the next point goes
        pen.Cursor = new ShapePoint(10, 5.5);
        Assert.AreEqual("M0,0 L10,0 L10,5.5", pen.ToPreviewData());

        pen.Add(new ShapePoint(10, 10));
        pen.Close();
        Assert.AreEqual("M0,0 L10,0 L10,10 L0,0 Z", pen.ToPreviewData());
    }

    [TestMethod]
    public void AddTest()
    {
        LayoutDocument document = new("Test", LayoutOrigin.Json, """{ "format": 2, "leds": [] }""", null, null, [], new ImageLibrary());
        PenDrawing pen = Draw((10, 10), (30, 10));
        pen.SetHandle(new ShapePoint(35, 15));
        pen.Add(new ShapePoint(20, 30));
        pen.Close();
        pen.Id = "Mouse1";

        Assert.IsNull(document.Add([pen.CreateLed(out _)]));
        LedLayout led = document.View!.Leds.Single();
        CollectionAssert.AreEqual(new[] { "Mouse1" }, document.SelectedLeds.ToArray());

        // The LED has the drawn shape
        ShapeBounds expected = pen.ToOutline().Bounds;
        ShapeBounds actual = PathEditor.GetOutline(led).Bounds;
        Assert.AreEqual(expected.X, actual.X, 0.01);
        Assert.AreEqual(expected.Y, actual.Y, 0.01);
        Assert.AreEqual(expected.Width, actual.Width, 0.01);
        Assert.AreEqual(expected.Height, actual.Height, 0.01);
    }

    #endregion
}
