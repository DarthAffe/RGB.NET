using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Layout.Authoring;

namespace RGB.NET.Layout.Tool.Tests;

[TestClass]
public class LayoutDrawingTest
{
    #region Helper

    private static DeviceLayout Load(string json) => DeviceLayoutSerializer.Load(new MemoryStream(Encoding.UTF8.GetBytes(json)));

    #endregion

    #region Tests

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
        string[] actual = LayoutDrawing.GetLabels(id).Select(x => string.Join("|", x)).ToArray();

        CollectionAssert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void GetBoundsTest()
    {
        Assert.AreEqual(new Rectangle(0, 0, 100, 50), LayoutDrawing.GetBounds(Load("""{ "format": 2, "w": 100, "h": 50, "leds": [ { "id": "Fan1", "x": 10, "y": 10 } ] }""")));
        Assert.AreEqual(new Rectangle(-5, 0, 105, 60), LayoutDrawing.GetBounds(Load("""{ "format": 2, "w": 100, "h": 50, "leds": [ { "id": "Fan1", "x": -5, "y": 50, "w": 10, "h": 10 } ] }""")));

        // Without a size and LEDs there is still an area
        Assert.AreEqual(new Rectangle(0, 0, 1, 1), LayoutDrawing.GetBounds(new DeviceLayout()));
    }

    [TestMethod]
    public void GetMarkedLedsTest()
    {
        const string JSON = """
                            { "format": 2, "w": 100, "h": 20, "leds": [
                              { "id": "Keyboard_A", "x": 0, "y": 0, "w": 0 },
                              { "id": "Keyboard_B", "x": 10, "y": 0, "w": 0 },
                              { "id": "Keyboard_C", "x": 20, "y": 0, "image": "Missing.png" }
                            ],
                            "variants": { "ISO": { "leds": [ { "id": "Keyboard_A", "x": 0, "y": 0 }, { "id": "Keyboard_D", "x": 200, "y": 0 } ] } } }
                            """;

        LayoutCheckResult result = LayoutChecker.Check(Encoding.UTF8.GetBytes(JSON), "Test.json", _ => false);
        DeviceLayout layout = result.Layout!;
        Assert.IsTrue(result.Problems.Any(x => x.Kind == LayoutProblemKind.MissingImage));

        // The variant fixes A, but D is outside; missing images mark nothing
        CollectionAssert.AreEquivalent(new[] { "Keyboard_A", "Keyboard_B" }, LayoutDrawing.GetMarkedLeds(layout, KeyboardLayoutType.Unknown, result.Problems).ToArray());
        CollectionAssert.AreEquivalent(new[] { "Keyboard_B", "Keyboard_D" }, LayoutDrawing.GetMarkedLeds(layout, KeyboardLayoutType.ISO, result.Problems).ToArray());
        CollectionAssert.AreEquivalent(new[] { "Keyboard_A", "Keyboard_B" }, LayoutDrawing.GetMarkedLeds(layout, KeyboardLayoutType.JIS, result.Problems).ToArray());
        Assert.IsTrue(LayoutDrawing.GetMarkedLeds(layout, KeyboardLayoutType.Unknown, result.Problems).Contains("keyboard_a"));
    }

    #endregion
}
