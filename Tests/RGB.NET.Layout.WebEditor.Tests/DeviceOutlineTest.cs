using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Layout.Authoring.Shapes;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Tests;

[TestClass]
public class DeviceOutlineTest
{
    #region Constants

    private static readonly Size UNIT = new(19.05f, 19.05f);

    private const string JSON = """{ "format": 2, "w": 100, "h": 50, "leds": [ { "id": "Mouse1", "x": 10, "y": 10, "w": 20, "h": 10 } ] }""";

    #endregion

    #region Helper

    private static LayoutDocument Open(string json = JSON) => new("Test", LayoutOrigin.Json, json, null, null, [], new ImageLibrary());

    #endregion

    #region Tests

    [TestMethod]
    public void OutlineTest()
    {
        // The device from 0,0 at its size
        Assert.AreEqual(new ShapeBounds(0, 0, 100, 50), PathEditor.GetOutline(Open().View!).Bounds);

        // Without a size the LEDs give it one
        Assert.AreEqual(new ShapeBounds(0, 0, 30, 20), PathEditor.GetOutline(Open("""{ "format": 2, "leds": [ { "id": "Mouse1", "x": 10, "y": 10, "w": 20, "h": 10 } ] }""").View!).Bounds);

        ShapeOutline circle = PathEditor.GetOutline(Open("""{ "format": 2, "w": 40, "h": 40, "shape": "Circle", "leds": [] }""").View!);
        Assert.IsTrue(circle.Figures[0].Segments.All(x => x.IsCurve));

        Assert.IsNull(PathEditor.GetOutline(Open("""{ "format": 2, "w": 40, "h": 40, "shape": "M0,0 L1,1 Z", "leds": [] }""").View!));
    }

    [TestMethod]
    public void EditTest()
    {
        LayoutDocument document = Open();
        PathEditor editor = PathEditor.Create(document.View!);
        Assert.IsTrue(editor.IsDevice);
        Assert.IsNull(editor.LedId);

        // The bottom right corner
        Assert.IsTrue(editor.StartDrag(new PathTarget(PathPart.Node, 0, 1), 100, 50, UNIT, SnapMode.Millimeter));
        editor.UpdateDrag(120, 60, false);
        ShapeOutline outline = editor.EndDrag(120, 60, false);

        // The size is fitted, the LEDs stay where they are
        Assert.IsNull(editor.Apply(document, outline));
        DeviceLayout layout = document.Layout!;
        Assert.AreEqual(120, layout.Width);
        Assert.AreEqual(60, layout.Height);
        Assert.AreEqual(Shape.Custom, layout.Shape);
        Assert.AreEqual("M0,0 L0.8333,0 L1,1 L0,0.8333 Z", layout.ShapeData);
        Assert.AreEqual(10, layout.Leds[0].X);

        editor.Sync(document.View!);
        Assert.AreEqual(new ShapeBounds(0, 0, 120, 60), editor.Outline.Bounds);

        document.Undo();
        Assert.AreEqual(Shape.Rectangle, document.Layout!.Shape);
        Assert.AreEqual(100, document.Layout.Width);
    }

    [TestMethod]
    public void ApplyTest()
    {
        LayoutDocument document = Open();

        // Drawn inside the device, it ends where the outline does
        Assert.IsNull(PathEditor.ApplyToDevice(document, ShapeOutline.Parse("M10,0 L80,5 L60,40.004 Z")));
        Assert.AreEqual(80, document.Layout!.Width);
        Assert.AreEqual(40.01f, document.Layout.Height);

        Assert.AreEqual("The outline has no width or no height.", PathEditor.ApplyToDevice(document, ShapeOutline.Parse("M0,0 L80,0 L40,0 Z")));
    }

    [TestMethod]
    public void MoveOriginTest()
    {
        LayoutDocument document = Open("""
                                       { "format": 2, "w": 100, "h": 50, "leds": [ { "id": "Mouse1", "x": 10, "y": 10, "w": 20, "h": 10 } ],
                                         "variants": { "ISO": { "leds": [ { "id": "Mouse2", "x": 50, "y": 10, "w": 20, "h": 10 } ] } } }
                                       """);
        document.Viewport.Resize(1000, 500);
        document.Viewport.Fit(new Rectangle(0, 0, 100, 50));
        (double screenX, double screenY) = document.Viewport.ToView(10, 10);

        // Further left and up, 0,0 goes there and the LEDs along
        Assert.IsNull(PathEditor.ApplyToDevice(document, ShapeOutline.Parse("M-5.004,-2 L100,0 L100,50 L0,50 Z")));
        DeviceLayout layout = document.Layout!;
        Assert.AreEqual(105.01f, layout.Width);
        Assert.AreEqual(52, layout.Height);
        Assert.AreEqual("M0.0001,0 L1,0.0385 L1,1 L0.0477,1 Z", layout.ShapeData);
        Assert.AreEqual(15.01f, layout.Leds[0].X);
        Assert.AreEqual(12, layout.Leds[0].Y);
        Assert.AreEqual(55.01f, layout.Variants[KeyboardLayoutType.ISO].Leds[0].X);

        // On the screen nothing moved
        (double movedX, double movedY) = document.Viewport.ToView(15.01, 12);
        Assert.AreEqual(screenX, movedX, 0.001);
        Assert.AreEqual(screenY, movedY, 0.001);
    }

    [TestMethod]
    public void PropertyTest()
    {
        LayoutDocument document = Open();

        Assert.IsNull(PropertyEdits.SetDeviceShape(document, Shape.Custom));
        Assert.AreEqual("M0,0 L1,0 L1,1 L0,1 Z", document.Layout!.ShapeData);

        Assert.IsNotNull(PropertyEdits.SetDevicePath(document, "L0,0"));
        Assert.IsNull(PropertyEdits.SetDevicePath(document, " M0,0 L1,0 L0.5,1 Z "));
        Assert.AreEqual("M0,0 L1,0 L0.5,1 Z", document.Layout!.ShapeData);

        Assert.IsNull(PropertyEdits.SetDeviceShape(document, Shape.Circle));
        Assert.AreEqual(Shape.Circle, document.Layout!.Shape);
        Assert.IsNull(document.Layout.ShapeData);
    }

    #endregion
}
