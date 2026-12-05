using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Tests;

[TestClass]
public class LayoutSceneTest
{
    #region Constants

    private const string ENTER = "M0,0 L0,0.5 L0.16666666666,0.5 L0.16666666666,1 L1,1 L1,0 Z";

    #endregion

    #region Helper

    private static DeviceLayout Load(string json) => DeviceLayoutSerializer.Load(new MemoryStream(Encoding.UTF8.GetBytes(json)));

    private static LayoutScene Create(string json, IReadOnlySet<string> marked = null, ImageLibrary images = null, string imageSet = null)
        => LayoutScene.Create(Load(json), marked ?? new HashSet<string>(), images ?? new ImageLibrary(), imageSet);

    #endregion

    #region Tests

    [TestMethod]
    public void ShapesTest()
    {
        LayoutScene scene = Create($$"""
                                     { "format": 2, "w": 100, "h": 50, "shape": "Circle", "leds": [
                                       { "id": "Keyboard_A", "x": 0, "y": 0 },
                                       { "id": "Keyboard_B", "x": 20, "y": 0, "shape": "Circle" },
                                       { "id": "Keyboard_Enter", "x": 40, "y": 0, "w": 30, "h": 40, "shape": "{{ENTER}}" },
                                       { "id": "Keyboard_C", "x": 80, "y": 0, "shape": "M0,0 X" }
                                     ] }
                                     """);

        Assert.AreEqual(Shape.Circle, scene.Shape);
        Assert.IsTrue(scene.HasSize);
        CollectionAssert.AreEqual(new[] { Shape.Rectangle, Shape.Circle, Shape.Custom, Shape.Rectangle }, scene.Leds.Select(x => x.Shape).ToArray());

        // Paths are in 0..1 of the LED, invalid ones are drawn as rectangles
        SceneLed enter = scene.Leds[2];
        Assert.AreEqual(ENTER, enter.Path);
        Assert.AreEqual("matrix(30 0 0 40 40 0)", enter.PathTransform);
        Assert.IsNull(scene.Leds[3].Path);
    }

    [TestMethod]
    public void BoundsTest()
    {
        LayoutScene scene = Create("""{ "format": 2, "leds": [ { "id": "Fan1", "x": -5, "y": 10, "w": 10, "h": 0 } ] }""");

        Assert.IsFalse(scene.HasSize);
        Assert.AreEqual(new Rectangle(-5, 0, 10, 10), scene.Bounds);
        Assert.IsFalse(scene.Leds.Single().HasSize);
        Assert.IsNull(scene.Leds.Single().Label);
    }

    [TestMethod]
    public void MarkedTest()
    {
        LayoutScene scene = Create("""{ "format": 2, "leds": [ { "id": "Keyboard_A", "x": 0, "y": 0 }, { "id": "Keyboard_B", "x": 20, "y": 0 } ] }""",
                                   new HashSet<string> { "Keyboard_B" });

        CollectionAssert.AreEqual(new[] { false, true }, scene.Leds.Select(x => x.IsMarked).ToArray());
    }

    [TestMethod]
    public void ImagesTest()
    {
        ImageLibrary images = new();
        images.Add("Device.png", "blob:device");
        images.Add("A.png", "blob:a");
        images.Add("A-DE.png", "blob:a-de");

        const string JSON = """
                            { "format": 2, "w": 100, "h": 50, "image": "Device.png", "leds": [
                              { "id": "Keyboard_A", "x": 0, "y": 0, "image": "A.png", "images": { "DE": "A-DE.png" } },
                              { "id": "Keyboard_B", "x": 20, "y": 0, "image": "B.png" }
                            ] }
                            """;

        LayoutScene scene = Create(JSON, images: images);
        Assert.AreEqual("blob:device", scene.ImageUrl);
        CollectionAssert.AreEqual(new[] { "blob:a", null }, scene.Leds.Select(x => x.ImageUrl).ToArray());

        // Without an image for the key the default one is shown
        scene = Create(JSON, images: images, imageSet: "DE");
        Assert.AreEqual("blob:device", scene.ImageUrl);
        CollectionAssert.AreEqual(new[] { "blob:a-de", null }, scene.Leds.Select(x => x.ImageUrl).ToArray());
    }

    [TestMethod]
    public void LabelTest()
    {
        SceneLabel label = LayoutScene.CreateLabel(new LedLayout { Id = "Keyboard_Escape", X = 0, Y = 0, Width = 19.05f, Height = 19.05f });
        CollectionAssert.AreEqual(new[] { "Escape" }, label.Lines.ToArray());
        Assert.AreEqual(3.5f, label.Size);
        Assert.AreEqual(9.525f, label.X);

        // The baseline is below the middle by half the height of the capitals
        Assert.AreEqual(9.525f + ((3.5f * 0.711f) / 2), label.Baselines.Single(), 0.0001f);

        // The long name does not fit, the split one is larger
        label = LayoutScene.CreateLabel(new LedLayout { Id = "Keyboard_GraveAccentAndTilde", X = 0, Y = 0, Width = 19.05f, Height = 19.05f });
        CollectionAssert.AreEqual(new[] { "GraveAccent", "AndTilde" }, label.Lines.ToArray());
        Assert.IsLessThan(label.Baselines[1], label.Baselines[0]);
        Assert.IsLessThanOrEqualTo((19.05f * 0.88f) + 0.001f, LayoutScene.Measure("GraveAccent") * label.Size);

        // Only the number of a LED of a strip fits
        label = LayoutScene.CreateLabel(new LedLayout { Id = "LedStripe12", X = 0, Y = 0, Width = 5, Height = 5 });
        CollectionAssert.AreEqual(new[] { "12" }, label.Lines.ToArray());

        Assert.IsNull(LayoutScene.CreateLabel(new LedLayout { Id = "Keyboard_Escape", X = 0, Y = 0, Width = 1, Height = 1 }));
    }

    [TestMethod]
    public void MeasureTest()
    {
        Assert.AreEqual(1.0f, LayoutScene.Measure("12"), 0.0001f);
        Assert.AreEqual(0.588f + 0.55f, LayoutScene.Measure("Aä"), 0.0001f);
        Assert.AreEqual(0, LayoutScene.Measure(""));
    }

    [TestMethod]
    public void FormatTest()
    {
        Assert.AreEqual("matrix(1.5 0 0 -0.0001 12345.6789 0)", LayoutScene.Format($"matrix({1.5f} 0 0 {-0.0001} {12345.67891} {0f})"));
        Assert.AreEqual("0.3333", LayoutScene.Format(1 / 3.0));
    }

    #endregion
}
