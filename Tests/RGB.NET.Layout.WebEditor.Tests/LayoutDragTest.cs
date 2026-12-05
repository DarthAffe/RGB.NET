using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Tests;

[TestClass]
public class LayoutDragTest
{
    #region Constants

    private const float UNIT = 19.05f;
    private const double TOLERANCE = 0.0001;

    private static readonly Size UNIT_SIZE = new(UNIT, UNIT);

    #endregion

    #region Tests

    [TestMethod]
    public void MoveTest()
    {
        LedLayout anchor = new() { Id = "Keyboard_A", X = Snapping.Units(0.25, UNIT), Y = 0, Width = UNIT, Height = UNIT };
        LedLayout other = new() { Id = "Keyboard_B", X = 30, Y = 0, Width = UNIT, Height = UNIT };
        LayoutDrag drag = LayoutDrag.Move([anchor, other], anchor, 5, 5, UNIT_SIZE, SnapMode.QuarterUnit);
        Assert.IsFalse(drag.HasChange);

        // The dragged LED lands on the grid, 0.25u + 10 mm is closest to 0.75u
        drag.Update(15, 6, false);
        Assert.AreEqual(Snapping.Units(0.75, UNIT), anchor.X + drag.OffsetX, TOLERANCE);
        Assert.AreEqual(0, drag.OffsetY);
        Assert.IsTrue(drag.HasChange);

        // Alt ignores the grid
        drag.Update(15, 6, true);
        Assert.AreEqual(10, drag.OffsetX, TOLERANCE);
        Assert.AreEqual(1, drag.OffsetY, TOLERANCE);
    }

    [TestMethod]
    public void ResizeTest()
    {
        LedLayout led = new() { Id = "Keyboard_A", X = 0, Y = 0, Width = UNIT, Height = UNIT };

        // The size is put on the grid
        LayoutDrag drag = LayoutDrag.Resize(led, ResizeHandle.Right, 19, 10, UNIT_SIZE, SnapMode.QuarterUnit);
        drag.Update(28, 12, false);
        Assert.AreEqual(new Rectangle(0, 0, Snapping.Units(1.5, UNIT), UNIT), drag.Bounds);
        Assert.IsTrue(drag.HasChange);

        // The right side stays where it is, the LED is not smaller than one step
        drag = LayoutDrag.Resize(led, ResizeHandle.Left | ResizeHandle.Bottom, 0, 19, UNIT_SIZE, SnapMode.QuarterUnit);
        drag.Update(30, 19 + UNIT, false);
        Assert.AreEqual(new Rectangle(Snapping.Units(0.75, UNIT), 0, Snapping.Units(0.25, UNIT), Snapping.Units(2, UNIT)), drag.Bounds);

        // Too little to get to the next step
        drag = LayoutDrag.Resize(led, ResizeHandle.Top, 10, 0, UNIT_SIZE, SnapMode.QuarterUnit);
        drag.Update(10, 2, false);
        Assert.IsFalse(drag.HasChange);
    }

    [TestMethod]
    public void BoxTest()
    {
        LayoutDrag drag = LayoutDrag.Box(10, 10, true);
        drag.Update(0, -2, false);

        Assert.IsTrue(drag.IsAdding);
        Assert.AreEqual(new Rectangle(0, -2, 10, 12), drag.Bounds);
        Assert.IsTrue(drag.IsInBox(new LedLayout { Id = "Keyboard_A", X = 1, Y = 1, Width = 5, Height = 5 }));

        // Only LEDs completely inside
        Assert.IsFalse(drag.IsInBox(new LedLayout { Id = "Keyboard_B", X = 5, Y = 5, Width = 10, Height = 5 }));
    }

    [TestMethod]
    public void MeasureTest()
    {
        LayoutDrag drag = LayoutDrag.Measure(10, 10);
        Assert.AreEqual(0, drag.Distance, TOLERANCE);

        // Without the grid, alt changes nothing
        drag.Update(13.3, 14, false);
        Assert.AreEqual(10, drag.StartX, TOLERANCE);
        Assert.AreEqual(10, drag.StartY, TOLERANCE);
        Assert.AreEqual(13.3, drag.EndX, TOLERANCE);
        Assert.AreEqual(14, drag.EndY, TOLERANCE);
        Assert.AreEqual(5.18556, drag.Distance, TOLERANCE);
        Assert.IsEmpty(drag.Leds);
    }

    #endregion
}
