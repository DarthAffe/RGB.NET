using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Layout.Authoring.Shapes;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Tests;

[TestClass]
public class PathEditorTest
{
    #region Constants

    private const float UNIT = 19.05f;
    private const double TOLERANCE = 0.0001;

    private static readonly Size UNIT_SIZE = new(UNIT, UNIT);

    // A rectangle from 10,10 to 30,20, its points are 30,10 30,20 10,20 and 10,10
    private const string JSON = """
                                { "format": 2, "leds": [
                                  { "id": "Mouse1", "x": 10, "y": 10, "w": 20, "h": 10 },
                                  { "id": "Mouse2", "x": 0, "y": 30, "w": 10, "h": 10, "shape": "Circle" },
                                  { "id": "Mouse3", "x": 0, "y": 50, "w": 10, "h": 10, "shape": "M0,0 L1,0 L0,1 Z" }
                                ] }
                                """;

    #endregion

    #region Helper

    private static LayoutDocument Open()
    {
        LayoutDocument document = new("Test", LayoutOrigin.Json, JSON, null, null, [], new ImageLibrary());
        Assert.IsTrue(document.CanEdit);
        return document;
    }

    private static LedLayout Led(LayoutDocument document, string id) => document.View!.Leds.Single(x => x.Id == id);

    private static PathEditor Edit(LayoutDocument document, string id)
    {
        document.Select([id]);
        PathEditor editor = PathEditor.Create(Led(document, id));
        Assert.IsNotNull(editor);
        return editor;
    }

    private static ShapePoint Node(PathEditor editor, int index) => editor.Outline.Figures[0].Segments[index].End;

    private static PathTarget Target(PathPart part, int index) => new(part, 0, index);

    private static void AssertPoint(double x, double y, ShapePoint point) => Assert.IsLessThan(TOLERANCE, point.DistanceTo(new ShapePoint(x, y)), $"{point} is not {x}, {y}");

    #endregion

    #region Tests

    [TestMethod]
    public void TargetTest()
    {
        PathTarget target = new(PathPart.Out, 1, 12);
        Assert.AreEqual("out:1:12", target.Name);
        Assert.AreEqual(target, PathTarget.Parse("out:1:12"));
        Assert.AreEqual(new PathTarget(PathPart.Segment, 0, 3), PathTarget.Parse("segment:0:3"));

        Assert.IsNull(PathTarget.Parse(null));
        Assert.IsNull(PathTarget.Parse("nw"));
        Assert.IsNull(PathTarget.Parse("node:0"));
        Assert.IsNull(PathTarget.Parse("node:-1:0"));
        Assert.IsNull(PathTarget.Parse("corner:0:0"));
        Assert.IsNull(PathTarget.Parse("3:0:0"));
    }

    [TestMethod]
    public void OutlineTest()
    {
        LayoutDocument document = Open();

        // Rectangles and circles become paths in mm
        ShapeOutline rectangle = PathEditor.GetOutline(Led(document, "Mouse1"))!;
        Assert.AreEqual(new ShapeBounds(10, 10, 20, 10), rectangle.Bounds);
        Assert.IsTrue(rectangle.Figures[0].Segments.All(x => !x.IsCurve));

        ShapeOutline circle = PathEditor.GetOutline(Led(document, "Mouse2"))!;
        Assert.HasCount(4, circle.Figures[0].Segments);
        Assert.IsTrue(Enumerable.Range(0, 4).All(i => PathEditor.IsSmooth(circle.Figures[0], i)));

        Assert.IsNull(PathEditor.GetOutline(new LedLayout { Id = "Mouse4", Shape = Shape.Custom, ShapeData = "L0,0" }));
    }

    [TestMethod]
    public void MoveNodeTest()
    {
        LayoutDocument document = Open();
        PathEditor editor = Edit(document, "Mouse1");

        Assert.IsTrue(editor.StartDrag(Target(PathPart.Node, 1), 30, 20, UNIT_SIZE, SnapMode.Millimeter));
        Assert.AreEqual(Target(PathPart.Node, 1), editor.Selected);

        editor.UpdateDrag(40.2, 24.9, false);
        AssertPoint(40, 25, Node(editor, 1));
        Assert.IsTrue(editor.HasChange);

        ShapeOutline outline = editor.EndDrag(40.2, 24.9, false);
        Assert.IsNotNull(outline);
        Assert.IsNull(editor.Dragged);

        // The LED is fitted to its shape
        Assert.IsNull(PathEditor.Apply(document, editor.LedId, outline));
        LedLayout led = Led(document, "Mouse1");
        Assert.AreEqual(new Rectangle(10, 10, 30, 15), new Rectangle(led.X, led.Y, led.Width, led.Height));
        Assert.AreEqual(Shape.Custom, led.Shape);
        Assert.AreEqual("M0,0 L0.6667,0 L1,1 L0,0.6667 Z", led.ShapeData);

        editor.Sync(led);
        AssertPoint(40, 25, Node(editor, 1));

        // Undone it is a rectangle again
        document.Undo();
        editor.Sync(Led(document, "Mouse1"));
        AssertPoint(30, 20, Node(editor, 1));
        Assert.AreEqual(Shape.Rectangle, Led(document, "Mouse1").Shape);
    }

    [TestMethod]
    public void SnapTest()
    {
        LayoutDocument document = Open();
        PathEditor editor = Edit(document, "Mouse1");

        // On 0.25u, the grab is kept
        Assert.IsTrue(editor.StartDrag(Target(PathPart.Node, 1), 31, 21, UNIT_SIZE, SnapMode.QuarterUnit));
        editor.UpdateDrag(41.3, 26.2, false);
        AssertPoint(Snapping.Units(2, UNIT), Snapping.Units(1.25, UNIT), Node(editor, 1));

        // Alt ignores the grid
        editor.UpdateDrag(41.3, 26.2, true);
        AssertPoint(40.3, 25.2, Node(editor, 1));

        // Back where it was is no change, canceled the path is as before
        editor.UpdateDrag(31, 21, true);
        Assert.IsFalse(editor.HasChange);
        editor.UpdateDrag(41.3, 26.2, true);
        editor.CancelDrag();
        AssertPoint(30, 20, Node(editor, 1));
        Assert.IsNull(editor.EndDrag(0, 0, false));
    }

    [TestMethod]
    public void HandleTest()
    {
        LayoutDocument document = Open();
        PathEditor editor = Edit(document, "Mouse2");
        ShapeFigure figure = editor.Outline.Figures[0];

        // The right point of the circle
        AssertPoint(10, 35, Node(editor, 0));
        ShapePoint handleIn = PathEditor.GetHandle(figure, 0, true)!.Value;
        double inLength = handleIn.DistanceTo(Node(editor, 0));

        // The other handle turns along and keeps its length
        Assert.IsTrue(editor.StartDrag(Target(PathPart.Out, 0), 10, 37.76, UNIT_SIZE, SnapMode.QuarterUnit));
        editor.UpdateDrag(12, 41.76, false);
        figure = editor.Outline.Figures[0];
        Assert.IsTrue(PathEditor.IsSmooth(figure, 0));
        Assert.AreEqual(inLength, PathEditor.GetHandle(figure, 0, true)!.Value.DistanceTo(Node(editor, 0)), TOLERANCE);

        // Handles are not put on the grid, with alt they go apart
        AssertPoint(12, 35 + (0.5522847498307936 * 5) + 4, PathEditor.GetHandle(figure, 0, false)!.Value);
        editor.UpdateDrag(12, 41.76, true);
        figure = editor.Outline.Figures[0];
        Assert.IsFalse(PathEditor.IsSmooth(figure, 0));
        AssertPoint(handleIn.X, handleIn.Y, PathEditor.GetHandle(figure, 0, true)!.Value);

        // A line has no handles
        PathEditor lines = Edit(document, "Mouse1");
        Assert.IsFalse(lines.StartDrag(Target(PathPart.In, 0), 30, 10, UNIT_SIZE, SnapMode.Off));
        Assert.IsFalse(lines.StartDrag(Target(PathPart.Node, 7), 30, 10, UNIT_SIZE, SnapMode.Off));
    }

    [TestMethod]
    public void InsertAndDeleteTest()
    {
        LayoutDocument document = Open();
        PathEditor editor = Edit(document, "Mouse1");

        // On the top, from 10,10 to 30,10, closest to where it is double-clicked
        ShapeOutline outline = editor.Insert(new PathTarget(PathPart.Segment, 0, 0), 15, 11);
        Assert.IsNotNull(outline);
        Assert.HasCount(5, outline.Figures[0].Segments);
        AssertPoint(15, 10, outline.Figures[0].Segments[0].End);
        Assert.AreEqual(Target(PathPart.Node, 0), editor.Selected);

        // The shape stays the same
        Assert.IsNull(PathEditor.Apply(document, editor.LedId, outline));
        LedLayout led = Led(document, "Mouse1");
        Assert.AreEqual(new Rectangle(10, 10, 20, 10), new Rectangle(led.X, led.Y, led.Width, led.Height));
        Assert.AreEqual("M0,0 L0.25,0 L1,0 L1,1 L0,1 Z", led.ShapeData);

        editor.Sync(led);
        outline = editor.DeleteSelected(out string error);
        Assert.IsNull(error);
        Assert.HasCount(4, outline!.Figures[0].Segments);
        Assert.IsNull(editor.Selected);

        // A curve keeps the outer handles
        PathEditor circle = Edit(document, "Mouse2");
        circle.Select(Target(PathPart.Node, 0));
        ShapeOutline merged = circle.DeleteSelected(out error)!;
        ShapeSegment segment = merged.Figures[0].Segments[0];
        Assert.IsTrue(segment.IsCurve);
        Assert.AreEqual(circle.Outline.Figures[0].Segments[0].Control1, segment.Control1);
        Assert.AreEqual(circle.Outline.Figures[0].Segments[1].Control2, segment.Control2);

        // A triangle keeps its points
        PathEditor triangle = Edit(document, "Mouse3");
        triangle.Select(Target(PathPart.Node, 1));
        Assert.IsNull(triangle.DeleteSelected(out error));
        Assert.AreEqual("A shape needs at least 3 points.", error);

        // Nothing selected, nothing removed
        triangle.Select(null);
        Assert.IsNull(triangle.DeleteSelected(out error));
        Assert.IsNull(error);
    }

    [TestMethod]
    public void ToggleTest()
    {
        LayoutDocument document = Open();
        PathEditor editor = Edit(document, "Mouse1");
        ShapeOutline before = editor.Outline;

        editor.Select(Target(PathPart.Node, 1));
        ShapeOutline smooth = editor.ToggleSelected()!;
        ShapeFigure figure = smooth.Figures[0];
        Assert.IsTrue(PathEditor.IsSmooth(figure, 1));

        // Along the line from 30,10 to 10,20, a third of the way to each neighbour
        AssertPoint(30 + (20 / (3 * Math.Sqrt(5))), 20 - (10 / (3 * Math.Sqrt(5))), PathEditor.GetHandle(figure, 1, true)!.Value);

        Assert.IsNull(PathEditor.Apply(document, editor.LedId, smooth));
        editor.Sync(Led(document, "Mouse1"));
        Assert.IsTrue(PathEditor.IsSmooth(editor.Outline.Figures[0], 1));

        // A corner again has lines again
        editor.Select(Target(PathPart.Node, 1));
        ShapeOutline corner = editor.ToggleSelected()!;
        Assert.IsTrue(corner.Figures[0].Segments.All(x => !x.IsCurve));
        Assert.HasCount(before.Figures[0].Segments.Length, corner.Figures[0].Segments);
    }

    [TestMethod]
    public void MoveSelectedTest()
    {
        LayoutDocument document = Open();
        PathEditor editor = Edit(document, "Mouse1");

        Assert.IsNull(editor.MoveSelected(1, 0));

        editor.Select(Target(PathPart.Node, 3));
        ShapeOutline outline = editor.MoveSelected(-5, -5)!;
        AssertPoint(5, 5, outline.Figures[0].Segments[3].End);
    }

    [TestMethod]
    public void ApplyTest()
    {
        LayoutDocument document = Open();
        PathEditor editor = Edit(document, "Mouse1");

        Assert.AreEqual("The shape has no width or no height.", PathEditor.Apply(document, editor.LedId, ShapeOutline.Parse("M0,0 L10,0 L20,0 Z")));

        document.Select(["Mouse2"]);
        Assert.AreEqual("Select the LED to change its shape.", PathEditor.Apply(document, editor.LedId, editor.Outline));
    }

    [TestMethod]
    public void SyncTest()
    {
        LayoutDocument document = Open();
        PathEditor editor = Edit(document, "Mouse1");
        editor.Select(Target(PathPart.Node, 3));

        // A drag keeps its path
        editor.StartDrag(Target(PathPart.Node, 3), 10, 10, UNIT_SIZE, SnapMode.Off);
        editor.UpdateDrag(5, 5, false);
        editor.Sync(Led(document, "Mouse1"));
        AssertPoint(5, 5, Node(editor, 3));
        editor.CancelDrag();

        // A selected point that is gone is not selected anymore
        PathEditor triangle = Edit(document, "Mouse3");
        triangle.Select(Target(PathPart.Node, 2));
        triangle.Sync(Led(document, "Mouse3"));
        Assert.IsNotNull(triangle.Selected);

        editor.Select(Target(PathPart.Node, 3));
        editor.Sync(Led(document, "Mouse3"));
        Assert.IsNull(editor.Selected);
    }

    #endregion
}
