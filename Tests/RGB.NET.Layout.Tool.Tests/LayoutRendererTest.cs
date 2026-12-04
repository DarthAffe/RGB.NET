using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SkiaSharp;

namespace RGB.NET.Layout.Tool.Tests;

[TestClass]
public class LayoutRendererTest
{
    #region Constants

    // Pixels around the device
    private const int MARGIN = 16;
    private const float SCALE = 4;

    private const string ENTER = "M0,0 L0,0.5 L0.16666666666,0.5 L0.16666666666,1 L1,1 L1,0 Z";

    #endregion

    #region Properties & Fields

    private string _root;

    #endregion

    #region Setup

    [TestInitialize]
    public void Initialize()
    {
        _root = Path.Combine(Path.GetTempPath(), $"RGB.NET.Layout.Tool.Tests.{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void Cleanup() => Directory.Delete(_root, true);

    #endregion

    #region Helper

    private static DeviceLayout Load(string json) => DeviceLayoutSerializer.Load(new MemoryStream(Encoding.UTF8.GetBytes(json)));

    private static SKBitmap RenderPng(DeviceLayout layout, LayoutRenderOptions options, out LayoutRenderResult result)
    {
        using MemoryStream stream = new();
        result = LayoutRenderer.Render(layout, stream, LayoutImageFormat.Png, options);
        return SKBitmap.Decode(stream.ToArray());
    }

    private static SKBitmap RenderPng(string json, bool labels = false, IReadOnlySet<string> marked = null)
        => RenderPng(Load(json), new LayoutRenderOptions { Scale = SCALE, Labels = labels, MarkedLeds = marked ?? new HashSet<string>() }, out _);

    // The pixel at a position in mm of the device
    private static SKColor At(SKBitmap bitmap, float x, float y) => bitmap.GetPixel(MARGIN + (int)(x * SCALE), MARGIN + (int)(y * SCALE));

    private static bool IsDevice(SKColor color) => (color.Red == color.Green) && (color.Green == color.Blue) && (color.Red is > 0xD0 and < 0xF0);

    private static bool IsLed(SKColor color) => (color.Blue > (color.Red + 0x10)) && (color.Blue > 0xC0);

    private static bool IsMarked(SKColor color) => color.Red > (color.Blue + 0x10);

    private static bool IsDark(SKColor color) => Math.Max(color.Red, Math.Max(color.Green, color.Blue)) < 0x60;

    private static bool HasDarkPixel(SKBitmap bitmap, float x, float y, float width, float height)
    {
        for (int i = MARGIN + (int)(x * SCALE); i < (MARGIN + (int)((x + width) * SCALE)); i++)
            for (int j = MARGIN + (int)(y * SCALE); j < (MARGIN + (int)((y + height) * SCALE)); j++)
                if (IsDark(bitmap.GetPixel(i, j)))
                    return true;

        return false;
    }

    private string WriteImage(string name, SKColor color)
    {
        using SKBitmap bitmap = new(8, 8);
        bitmap.Erase(color);
        using SKData data = bitmap.Encode(SKEncodedImageFormat.Png, 100);

        string path = Path.Combine(_root, name);
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }

    #endregion

    #region Tests

    [TestMethod]
    public void SizeTest()
    {
        using SKBitmap bitmap = RenderPng("""{ "format": 2, "w": 100, "h": 50, "leds": [ { "id": "Keyboard_A", "x": 10, "y": 10 } ] }""");
        Assert.AreEqual(100 * SCALE + 2 * MARGIN, bitmap.Width);
        Assert.AreEqual(50 * SCALE + 2 * MARGIN, bitmap.Height);

        // LEDs outside of the device are in the image as well
        using SKBitmap outside = RenderPng("""{ "format": 2, "w": 100, "h": 50, "leds": [ { "id": "Keyboard_A", "x": -10, "y": 0, "w": 5, "h": 5 }, { "id": "Keyboard_B", "x": 0, "y": 60, "w": 5, "h": 5 } ] }""");
        Assert.AreEqual(110 * SCALE + 2 * MARGIN, outside.Width);
        Assert.AreEqual(65 * SCALE + 2 * MARGIN, outside.Height);

        // Without a device size the LEDs decide
        using SKBitmap leds = RenderPng("""{ "format": 2, "leds": [ { "id": "Keyboard_A", "x": 10, "y": 20, "w": 30, "h": 5 } ] }""");
        Assert.AreEqual(40 * SCALE + 2 * MARGIN, leds.Width);
        Assert.AreEqual(25 * SCALE + 2 * MARGIN, leds.Height);
    }

    [TestMethod]
    public void ScaleTest()
    {
        Assert.AreEqual(2000 / 440f, LayoutRenderer.GetScale(Load("""{ "format": 2, "w": 440, "h": 150 }""")), 0.0001);
        Assert.AreEqual(10, LayoutRenderer.GetScale(Load("""{ "format": 2, "w": 60, "h": 120 }""")));
        Assert.AreEqual(2, LayoutRenderer.GetScale(Load("""{ "format": 2, "w": 2000, "h": 10 }""")));

        // Very long devices are made smaller to fit
        DeviceLayout strip = Load("""{ "format": 2, "w": 6000, "h": 10 }""");
        Assert.IsLessThan(2, LayoutRenderer.GetScale(strip));
        using SKBitmap bitmap = RenderPng(strip, new LayoutRenderOptions(), out LayoutRenderResult result);
        Assert.IsTrue(result.Width is > (LayoutRenderer.MAX_SIZE - 2) and <= LayoutRenderer.MAX_SIZE, result.Width.ToString());
        Assert.AreEqual(result.Width, bitmap.Width);
    }

    [TestMethod]
    public void TooLargeTest()
    {
        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(()
            => LayoutRenderer.Render(Load("""{ "format": 2, "w": 1000, "h": 10 }"""), new MemoryStream(), LayoutImageFormat.Png, new LayoutRenderOptions { Scale = 10 }));
        StringAssert.StartsWith(exception.Message, "The image would be 10032 x 132 px, which is more than 8192 px. Use a smaller scale.");
    }

    [TestMethod]
    public void ColorsTest()
    {
        using SKBitmap bitmap = RenderPng("""{ "format": 2, "w": 100, "h": 50, "leds": [ { "id": "Keyboard_A", "x": 10, "y": 10, "w": 20, "h": 20 }, { "id": "Keyboard_B", "x": 50, "y": 10, "w": 20, "h": 20 } ] }""",
                                          marked: new HashSet<string> { "Keyboard_B" });

        Assert.AreEqual(SKColors.White, bitmap.GetPixel(2, 2));
        Assert.IsTrue(IsDevice(At(bitmap, 5, 5)), At(bitmap, 5, 5).ToString());
        Assert.IsTrue(IsLed(At(bitmap, 20, 20)), At(bitmap, 20, 20).ToString());
        Assert.IsTrue(IsMarked(At(bitmap, 60, 20)), At(bitmap, 60, 20).ToString());
    }

    [TestMethod]
    public void ShapesTest()
    {
        using SKBitmap bitmap = RenderPng($$"""
                                            { "format": 2, "w": 100, "h": 50, "leds": [
                                              { "id": "Fan1", "x": 10, "y": 10, "w": 20, "h": 20, "shape": "Circle" },
                                              { "id": "Keyboard_Enter", "x": 50, "y": 10, "w": 30, "h": 40, "shape": "{{ENTER}}" },
                                              { "id": "Keyboard_A", "x": 85, "y": 10, "w": 10, "h": 10, "shape": "M0,0 X1,1" }
                                            ] }
                                            """);

        // The corner of the circle's box is the device
        Assert.IsTrue(IsLed(At(bitmap, 20, 20)));
        Assert.IsTrue(IsDevice(At(bitmap, 11, 11)), At(bitmap, 11, 11).ToString());

        // The notch of the enter is the device
        Assert.IsTrue(IsLed(At(bitmap, 65, 20)));
        Assert.IsTrue(IsLed(At(bitmap, 70, 45)));
        Assert.IsTrue(IsDevice(At(bitmap, 52, 45)), At(bitmap, 52, 45).ToString());

        // An invalid path is drawn as the box
        Assert.IsTrue(IsLed(At(bitmap, 86, 11)));
    }

    [TestMethod]
    public void LabelsTest()
    {
        const string JSON = """{ "format": 2, "w": 100, "h": 50, "leds": [ { "id": "Keyboard_Escape", "x": 10, "y": 10, "w": 20, "h": 20 }, { "id": "Keyboard_A", "x": 50, "y": 10, "w": 0.5, "h": 0.5 } ] }""";

        using SKBitmap labeled = RenderPng(JSON, true);
        Assert.IsTrue(HasDarkPixel(labeled, 10, 10, 20, 20));

        // Too small to be read
        Assert.IsFalse(HasDarkPixel(labeled, 50, 10, 0.5f, 0.5f));

        using SKBitmap unlabeled = RenderPng(JSON);
        Assert.IsFalse(HasDarkPixel(unlabeled, 10, 10, 20, 20));
    }

    [TestMethod]
    [DataRow("Keyboard_Escape", "Escape", "", "")]
    [DataRow("Keyboard_GraveAccentAndTilde", "GraveAccentAndTilde", "GraveAccent|AndTilde", "")]
    [DataRow("Keyboard_NumPad7", "NumPad7", "Num|Pad7", "")]
    [DataRow("Keyboard_F12", "F12", "F|12", "")]
    [DataRow("LedStripe12", "LedStripe12", "Led|Stripe12", "12")]
    [DataRow("Fan1", "Fan1", "Fan|1", "1")]
    [DataRow("Logo", "Logo", "", "")]
    [DataRow("Keyboard_", "Keyboard_", "", "")]
    public void GetLabelsTest(string id, string full, string split, string number)
    {
        string[] expected = new[] { full, split, number }.Where(x => x.Length > 0).ToArray();
        string[] actual = LayoutRenderer.GetLabels(id).Select(x => string.Join("|", x)).ToArray();

        CollectionAssert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void ImagesTest()
    {
        WriteImage("Device.png", SKColors.Lime);
        WriteImage("Key.png", SKColors.Red);
        File.WriteAllText(Path.Combine(_root, "Broken.png"), "no png");

        DeviceLayout layout = Load("""
                                   { "format": 2, "w": 100, "h": 50, "image": "Device.png", "leds": [
                                     { "id": "Keyboard_A", "x": 10, "y": 10, "w": 20, "h": 20, "image": "Key.png" },
                                     { "id": "Keyboard_B", "x": 50, "y": 10, "w": 20, "h": 20, "image": "Broken.png" },
                                     { "id": "Keyboard_C", "x": 75, "y": 10, "w": 20, "h": 20, "image": "Missing.png" }
                                   ] }
                                   """);

        using SKBitmap bitmap = RenderPng(layout, new LayoutRenderOptions { Scale = SCALE, Labels = false, ImageDirectory = _root }, out LayoutRenderResult result);
        SKColor device = At(bitmap, 5, 5);
        Assert.IsTrue((device.Green == 0xFF) && (device.Red == 0) && (device.Blue == 0), device.ToString());

        // The LED is drawn over its image
        SKColor key = At(bitmap, 20, 20);
        Assert.IsTrue((key.Red > 0xC0) && (key.Green < 0x40), key.ToString());

        // Missing images are reported by the checks, broken ones here
        CollectionAssert.AreEqual(new[] { "Broken.png" }, result.UnreadableImages.ToArray());

        // Without a directory there are no images
        using SKBitmap withoutImages = RenderPng(layout, new LayoutRenderOptions { Scale = SCALE, Labels = false }, out LayoutRenderResult withoutResult);
        Assert.IsTrue(IsDevice(At(withoutImages, 5, 5)));
        Assert.IsEmpty(withoutResult.UnreadableImages);
    }

    [TestMethod]
    public void NoSizeTest()
    {
        // Drawn as a cross, without a label
        using SKBitmap bitmap = RenderPng("""{ "format": 2, "w": 100, "h": 50, "leds": [ { "id": "Keyboard_A", "x": 50, "y": 25, "w": 0 } ] }""", true);
        Assert.IsTrue(IsMarked(At(bitmap, 50, 25)), At(bitmap, 50, 25).ToString());
    }

    [TestMethod]
    public void SvgTest()
    {
        using MemoryStream stream = new();
        LayoutRenderResult result = LayoutRenderer.Render(Load("""{ "format": 2, "w": 100, "h": 50, "leds": [ { "id": "Keyboard_Escape", "x": 10, "y": 10, "w": 20, "h": 20 } ] }"""),
                                                          stream, LayoutImageFormat.Svg, new LayoutRenderOptions { Scale = SCALE });
        string svg = Encoding.UTF8.GetString(stream.ToArray());

        Assert.AreEqual(432, result.Width);
        StringAssert.Contains(svg, "<svg");
        StringAssert.Contains(svg, "width=\"432\" height=\"232\"");
        StringAssert.Contains(svg, "<path");

        // Labels are paths, the font is not needed to view it
        Assert.DoesNotContain("<text", svg);
    }

    #endregion
}
