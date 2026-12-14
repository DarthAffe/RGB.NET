using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Tests;

[TestClass]
public class ViewportTest
{
    #region Constants

    private const double TOLERANCE = 0.0001;

    // The margin around a fitted area in px
    private const double MARGIN = 24;

    #endregion

    #region Tests

    [TestMethod]
    public void FitTest()
    {
        Viewport viewport = new();
        Assert.IsFalse(viewport.IsPlaced);

        // Fitted before the size is known, it is done once it is
        viewport.Fit(new Rectangle(0, 0, 400, 100));
        Assert.IsTrue(viewport.IsPlaced);
        Assert.IsTrue(viewport.IsFitted);

        viewport.Resize(1000, 500);
        double scale = (1000 - (2 * MARGIN)) / 400.0;
        Assert.AreEqual(scale, viewport.Scale, TOLERANCE);
        Assert.AreEqual(200 - (500 / scale), viewport.Left, TOLERANCE);
        Assert.AreEqual(50 - (250 / scale), viewport.Top, TOLERANCE);

        // It stays fitted while the size changes
        viewport.Resize(500, 500);
        Assert.AreEqual((500 - (2 * MARGIN)) / 400.0, viewport.Scale, TOLERANCE);
        (double x, double y) = viewport.ToLayout(250, 250);
        Assert.AreEqual(200, x, TOLERANCE);
        Assert.AreEqual(50, y, TOLERANCE);
    }

    [TestMethod]
    public void ZoomTest()
    {
        Viewport viewport = new();
        viewport.Resize(1000, 500);
        viewport.Fit(new Rectangle(0, 0, 400, 100));

        // The position under the pointer stays where it is
        (double x, double y) = viewport.ToLayout(100, 400);
        double scale = viewport.Scale;
        viewport.ZoomAt(2, 100, 400);
        Assert.AreEqual(scale * 2, viewport.Scale, TOLERANCE);
        (double zoomedX, double zoomedY) = viewport.ToLayout(100, 400);
        Assert.AreEqual(x, zoomedX, TOLERANCE);
        Assert.AreEqual(y, zoomedY, TOLERANCE);

        // Zooming stops following the size
        Assert.IsFalse(viewport.IsFitted);
        viewport.Resize(500, 500);
        Assert.AreEqual(scale * 2, viewport.Scale, TOLERANCE);

        viewport.ZoomAt(1e9, 0, 0);
        Assert.AreEqual(Viewport.MAX_SCALE, viewport.Scale);
        viewport.ZoomBy(1e-12);
        Assert.AreEqual(Viewport.MIN_SCALE, viewport.Scale);
        viewport.ZoomBy(double.NaN);
        viewport.ZoomBy(-1);
        Assert.AreEqual(Viewport.MIN_SCALE, viewport.Scale);

        viewport.ZoomBy(Viewport.ACTUAL_SIZE / Viewport.MIN_SCALE);
        Assert.AreEqual(1, viewport.Zoom, TOLERANCE);
    }

    [TestMethod]
    public void PanTest()
    {
        Viewport viewport = new();
        viewport.Resize(1000, 500);
        viewport.Fit(new Rectangle(0, 0, 400, 100));
        double left = viewport.Left, top = viewport.Top;

        // Dragging to the right moves the layout to the right
        viewport.Pan(viewport.Scale * 10, viewport.Scale * -5);
        Assert.AreEqual(left - 10, viewport.Left, TOLERANCE);
        Assert.AreEqual(top + 5, viewport.Top, TOLERANCE);
        Assert.IsFalse(viewport.IsFitted);
    }

    [TestMethod]
    public void ShowTest()
    {
        Viewport viewport = new();
        viewport.Resize(1000, 500);
        viewport.Fit(new Rectangle(0, 0, 400, 100));
        double left = viewport.Left, scale = viewport.Scale;

        // Something visible is left where it is
        viewport.Show(new Rectangle(10, 10, 20, 20));
        Assert.AreEqual(left, viewport.Left, TOLERANCE);
        Assert.IsTrue(viewport.IsFitted);

        // Something outside is moved into the middle
        viewport.Show(new Rectangle(1000, 0, 20, 20));
        Assert.AreEqual(scale, viewport.Scale, TOLERANCE);
        (double x, double y) = viewport.ToLayout(500, 250);
        Assert.AreEqual(1010, x, TOLERANCE);
        Assert.AreEqual(10, y, TOLERANCE);

        // Something too large to fit zooms out
        viewport.Show(new Rectangle(0, 0, 4000, 100));
        Assert.AreEqual((1000 - (2 * MARGIN)) / 4000.0, viewport.Scale, TOLERANCE);
    }

    [TestMethod]
    public void ViewBoxTest()
    {
        Viewport viewport = new();
        viewport.Resize(800, 400);
        viewport.Fit(new Rectangle(-10, 0, 20, 10));

        // The visible area in mm, numbers with a '.'
        double width = 800 / viewport.Scale, height = 400 / viewport.Scale;
        Assert.AreEqual(string.Create(CultureInfo.InvariantCulture, $"{-width / 2:0.####} {5 - (height / 2):0.####} {width:0.####} {height:0.####}"), viewport.ViewBox);
    }

    [TestMethod]
    public void ToViewTest()
    {
        Viewport viewport = new();
        viewport.Resize(800, 400);
        viewport.Fit(new Rectangle(-10, 0, 20, 10));
        viewport.ZoomAt(1.5, 100, 50);

        // The way back of ToLayout
        (double x, double y) = viewport.ToView(3, 4);
        (double layoutX, double layoutY) = viewport.ToLayout(x, y);
        Assert.AreEqual(3, layoutX, TOLERANCE);
        Assert.AreEqual(4, layoutY, TOLERANCE);

        (x, y) = viewport.ToView(viewport.Left, viewport.Top);
        Assert.AreEqual(0, x, TOLERANCE);
        Assert.AreEqual(0, y, TOLERANCE);
    }

    #endregion
}
