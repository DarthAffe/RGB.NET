using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Layout.Authoring;

namespace RGB.NET.Layout.Tool.Tests;

[TestClass]
public class LayoutCheckerTest
{
    #region Helper

    private static LayoutCheckResult Check(string json, Func<string, bool> imageExists = null)
        => LayoutChecker.Check(Encoding.UTF8.GetBytes(json), "test.json", imageExists);

    private static LayoutProblem Single(string json, Func<string, bool> imageExists = null)
    {
        LayoutCheckResult result = Check(json, imageExists);
        Assert.HasCount(1, result.Problems, string.Join(Environment.NewLine, result.Problems));
        return result.Problems[0];
    }

    #endregion

    #region Tests

    [TestMethod]
    public void NoProblemsTest()
    {
        LayoutCheckResult result = Check("""
                                         { "format": 2, "type": "Keyboard", "w": 60, "h": 20, "image": "Device.png",
                                           "leds": [ { "row": { "x": 0, "y": 0 }, "w": 19, "h": 19, "leds": [ "Keyboard_A", "Keyboard_B", { "id": "Keyboard_C", "shape": "Circle" } ] } ] }
                                         """, _ => true);

        Assert.IsEmpty(result.Problems);
        Assert.IsFalse(result.HasErrors);
        Assert.HasCount(3, result.Layout.Leds);
    }

    [TestMethod]
    public void LoadErrorTest()
    {
        LayoutCheckResult result = Check("""
                                         { "format": 2,
                                           "leds": [ { "id": "Keyboard_A", "x": 0, "y": 0, "wdth": 5 } ] }
                                         """);

        Assert.IsNull(result.Layout);
        Assert.IsTrue(result.HasErrors);
        Assert.HasCount(1, result.Problems);
        Assert.AreEqual(new LayoutProblem(LayoutProblemSeverity.Error, "Unknown property 'wdth' in a LED entry. Did you mean 'w'?", "test.json", 2, 51), result.Problems[0]);
    }

    [TestMethod]
    public void UnknownIdTest()
    {
        LayoutProblem problem = Single("""
                                       { "format": 2,
                                         "leds": [
                                           { "id": "Keyboard_Escap", "x": 0, "y": 0 }
                                         ] }
                                       """);

        Assert.AreEqual(LayoutProblemSeverity.Warning, problem.Severity);
        Assert.AreEqual("'Keyboard_Escap' is not a LED id of this version of RGB.NET, the LED is skipped when the layout is applied. Did you mean 'Keyboard_Escape'?", problem.Message);
        Assert.AreEqual(3, problem.Line);
        Assert.AreEqual(13, problem.Position);
        Assert.AreEqual("Keyboard_Escap", problem.Led);
        Assert.AreEqual(KeyboardLayoutType.Unknown, problem.Variant);
    }

    [TestMethod]
    public void OverlapTest()
    {
        LayoutProblem problem = Single("""{ "format": 2, "leds": [ { "id": "Keyboard_A", "x": 0, "y": 0 }, { "id": "Keyboard_B", "x": 10, "y": 0 } ] }""");
        Assert.AreEqual("The LED 'Keyboard_B' overlaps 'Keyboard_A'.", problem.Message);
        Assert.AreEqual("Keyboard_B", problem.Led);

        // Less than 0.01 mm is rounding
        Assert.IsEmpty(Check("""{ "format": 2, "leds": [ { "id": "Keyboard_A", "x": 0, "y": 0, "w": 10 }, { "id": "Keyboard_B", "x": 9.995, "y": 0 } ] }""").Problems);
    }

    [TestMethod]
    public void StackedLedsTest()
    {
        // Every LED is reported once, not every pair
        LayoutCheckResult result = Check($$"""{ "format": 2, "leds": [ {{string.Join(", ", Enumerable.Range(1, 144).Select(x => $$"""{ "id": "LedStripe{{x}}", "x": 0, "y": 0 }"""))}} ] }""");

        Assert.HasCount(143, result.Problems);
        CollectionAssert.AllItemsAreUnique(result.Problems.Select(x => x.Led).ToArray());
        Assert.AreEqual("The LED 'LedStripe2' overlaps 'LedStripe1'.", result.Problems[0].Message);
        Assert.AreEqual("The LED 'LedStripe3' overlaps 'LedStripe1' and 1 other.", result.Problems[1].Message);
        Assert.AreEqual("The LED 'LedStripe144' overlaps 'LedStripe1' and 142 others.", result.Problems[^1].Message);
    }

    [TestMethod]
    public void ShapesOverlapTest()
    {
        // The boxes overlap at the corner, the circles do not
        Assert.IsEmpty(Check("""{ "format": 2, "leds": [ { "id": "Fan1", "x": 0, "y": 0, "w": 10, "h": 10, "shape": "Circle" }, { "id": "Fan2", "x": 8, "y": 8, "w": 10, "h": 10, "shape": "Circle" } ] }""").Problems);
        Assert.HasCount(1, Check("""{ "format": 2, "leds": [ { "id": "Fan1", "x": 0, "y": 0, "w": 10, "h": 10, "shape": "Circle" }, { "id": "Fan2", "x": 5, "y": 0, "w": 10, "h": 10, "shape": "Circle" } ] }""").Problems);

        // A key in the notch of an ISO enter touches it
        const string ENTER = """{ "id": "Keyboard_Enter", "x": 0, "y": 0, "w": 30, "h": 40, "shape": "M0,0 L0,0.5 L0.16666666666,0.5 L0.16666666666,1 L1,1 L1,0 Z" }""";
        Assert.IsEmpty(Check($$"""{ "format": 2, "leds": [ {{ENTER}}, { "id": "Keyboard_NonUsTilde", "x": -15, "y": 20, "w": 20, "h": 20 } ] }""").Problems);
        Assert.AreEqual("The LED 'Keyboard_NonUsTilde' overlaps 'Keyboard_Enter'.",
                        Single($$"""{ "format": 2, "leds": [ {{ENTER}}, { "id": "Keyboard_NonUsTilde", "x": -15, "y": 10, "w": 20, "h": 20 } ] }""").Message);

        // Pieces of a slice share an edge, the rounding of their paths moves it by less than 0.01 mm
        Assert.IsEmpty(Check("""
                             { "format": 2, "leds": [
                               { "id": "Mouse1", "x": 0, "y": 0, "w": 40, "h": 10, "shape": "M0,0 L1,0 L0.0002,1 Z" },
                               { "id": "Mouse2", "x": 0, "y": 0, "w": 40, "h": 10, "shape": "M1,0 L1,1 L0,1 Z" } ] }
                             """).Problems);
        Assert.HasCount(1, Check("""
                                 { "format": 2, "leds": [
                                   { "id": "Mouse1", "x": 0, "y": 0, "w": 40, "h": 10, "shape": "M0,0 L1,0 L0.25,1 Z" },
                                   { "id": "Mouse2", "x": 0, "y": 0, "w": 40, "h": 10, "shape": "M1,0 L1,1 L0,1 Z" } ] }
                                 """).Problems);
    }

    [TestMethod]
    public void OutsideTest()
    {
        LayoutCheckResult result = Check("""{ "format": 2, "w": 20, "h": 20.5, "leds": [ { "id": "Keyboard_A", "x": 10, "y": 0 }, { "id": "Keyboard_B", "x": -1, "y": 40 } ] }""");

        CollectionAssert.AreEqual(new[]
                                  {
                                      "The LED 'Keyboard_A' is outside of the device, which is 20 x 20.5 mm.",
                                      "The LED 'Keyboard_B' is outside of the device, which is 20 x 20.5 mm."
                                  }, result.Problems.Select(x => x.Message).ToArray());

        // Without a size there is no outside
        Assert.IsEmpty(Check("""{ "format": 2, "leds": [ { "id": "Keyboard_A", "x": -10, "y": 1000 } ] }""").Problems);
    }

    [TestMethod]
    public void NoSizeTest()
    {
        Assert.AreEqual("The LED 'Keyboard_A' has no size.", Single("""{ "format": 2, "leds": [ { "id": "Keyboard_A", "x": 0, "y": 0, "w": 0 } ] }""").Message);
    }

    [TestMethod]
    public void InvalidPathTest()
    {
        Assert.AreEqual("The shape of the LED 'Keyboard_A' is not a valid path. The command 'L' at position 6 needs 2 numbers.",
                        Single("""{ "format": 2, "leds": [ { "id": "Keyboard_A", "x": 0, "y": 0, "shape": "M0,0 L1" } ] }""").Message);

        Assert.AreEqual("The shape of the device is not a valid path. The shape data has the unknown command 'X' at position 6.",
                        Single("""{ "format": 2, "shape": "M0,0 X1,1" }""").Message);
    }

    [TestMethod]
    [DataRow("""{ "format": 3 }""", LayoutProblemKind.Load)]
    [DataRow("""{ "format": 2, "leds": [ { "id": "Keyboard_Escap", "x": 0, "y": 0 } ] }""", LayoutProblemKind.UnknownLed)]
    [DataRow("""{ "format": 2, "leds": [ { "id": "Keyboard_A", "x": 0, "y": 0, "h": 0 } ] }""", LayoutProblemKind.NoSize)]
    [DataRow("""{ "format": 2, "leds": [ { "id": "Keyboard_A", "x": 0, "y": 0, "shape": "M0,0 L1" } ] }""", LayoutProblemKind.InvalidShape)]
    [DataRow("""{ "format": 2, "w": 10, "h": 10, "leds": [ { "id": "Keyboard_A", "x": 5, "y": 0 } ] }""", LayoutProblemKind.OutsideDevice)]
    [DataRow("""{ "format": 2, "leds": [ { "id": "Keyboard_A", "x": 0, "y": 0 }, { "id": "Keyboard_B", "x": 1, "y": 1 } ] }""", LayoutProblemKind.Overlap)]
    [DataRow("""{ "format": 2, "image": "Missing.png" }""", LayoutProblemKind.MissingImage)]
    public void KindTest(string json, LayoutProblemKind kind)
    {
        LayoutCheckResult result = Check(json, _ => false);
        Assert.HasCount(1, result.Problems);
        Assert.AreEqual(kind, result.Problems[0].Kind);
    }

    [TestMethod]
    public void ImagesTest()
    {
        LayoutCheckResult result = Check("""
                                         { "format": 2, "image": "Device.png",
                                           "images": { "DE": "Device_DE.png" },
                                           "leds": [
                                             { "id": "Keyboard_A", "x": 0, "y": 0, "image": "Key.png" },
                                             { "id": "Keyboard_B", "x": 20, "y": 0, "image": "Key.png", "images": { "DE": "Key_DE.png" } }
                                           ] }
                                         """, image => image == "Device.png");

        // Every missing image once, at its first use
        CollectionAssert.AreEqual(new[]
                                  {
                                      "test.json(2,3): warning: The image 'Device_DE.png' does not exist.",
                                      "test.json(4,13): warning: The image 'Key.png' does not exist.",
                                      "test.json(5,13): warning: The image 'Key_DE.png' does not exist."
                                  }, result.Problems.Select(x => x.ToString()).ToArray());

        // Not checked without a way to look them up
        Assert.IsEmpty(Check("""{ "format": 2, "image": "Device.png" }""").Problems);
    }

    [TestMethod]
    public void VariantImagesTest()
    {
        LayoutCheckResult result = Check("""
                                         { "format": 2, "image": "Device.png",
                                           "variants": {
                                             "ISO": { "image": "Device_ISO.png" },
                                             "JIS": { "images": { "White": "Device_JIS_White.png" } }
                                           } }
                                         """, image => image == "Device.png");

        // At the variant, which is shown with the problem
        CollectionAssert.AreEqual(new[]
                                  {
                                      "test.json(3,14): warning: The image 'Device_ISO.png' does not exist.",
                                      "test.json(4,14): warning: The image 'Device_JIS_White.png' does not exist."
                                  }, result.Problems.Select(x => x.ToString()).ToArray());
        CollectionAssert.AreEqual(new[] { KeyboardLayoutType.ISO, KeyboardLayoutType.JIS }, result.Problems.Select(x => x.Variant).ToArray());
    }

    [TestMethod]
    public void VariantTest()
    {
        LayoutCheckResult result = Check("""
                                         { "format": 2,
                                           "leds": [
                                             { "id": "Keyboard_A", "x": 0, "y": 0 },
                                             { "id": "Keyboard_B", "x": 19.05, "y": 0 },
                                             { "id": "Keyboard_C", "x": 10, "y": 0 }
                                           ],
                                           "variants": { "ISO": { "leds": [
                                             { "id": "Keyboard_B", "x": 15, "y": 0 },
                                             { "id": "Keyboard_Escap", "x": 100, "y": 0 }
                                           ] } } }
                                         """);

        CollectionAssert.AreEqual(new[]
                                  {
                                      "test.json(5,13): warning: The LED 'Keyboard_C' overlaps 'Keyboard_A' and 1 other.",
                                      "test.json(8,13): warning: The LED 'Keyboard_B' overlaps 'Keyboard_A' and 1 other in the variant 'ISO'.",
                                      "test.json(9,13): warning: 'Keyboard_Escap' in the variant 'ISO' is not a LED id of this version of RGB.NET, the LED is skipped when the layout is applied. Did you mean 'Keyboard_Escape'?"
                                  }, result.Problems.Select(x => x.ToString()).ToArray());

        Assert.AreEqual(KeyboardLayoutType.ISO, result.Problems[1].Variant);
    }

    [TestMethod]
    public void XmlTest()
    {
        LayoutCheckResult result = Check("""
                                         <Device>
                                           <Leds>
                                             <Led Id="Keyboard_A"><X>0</X><Y>0</Y></Led>
                                             <Led Id="Keyboard_A"><X>0</X><Y>0</Y></Led>
                                             <Led Id="Keyboard_Escap"><X>100</X><Y>0</Y></Led>
                                           </Leds>
                                         </Device>
                                         """);

        // XML layouts have no locations
        CollectionAssert.AreEqual(new[]
                                  {
                                      "test.json: warning: The LED 'Keyboard_A' is defined more than once, the last definition is used.",
                                      "test.json: warning: 'Keyboard_Escap' is not a LED id of this version of RGB.NET, the LED is skipped when the layout is applied. Did you mean 'Keyboard_Escape'?"
                                  }, result.Problems.Select(x => x.ToString()).ToArray());
    }

    [TestMethod]
    public void CheckFileTest()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"RGB.NET.Layout.Tool.Tests.{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(directory, "Images"));
        try
        {
            string path = Path.Combine(directory, "Layout.json");
            File.WriteAllText(path, """{ "format": 2, "image": "Images/Device.png", "images": { "DE": "Images/Missing.png" } }""");
            File.WriteAllBytes(Path.Combine(directory, "Images", "Device.png"), []);

            // Images are relative to the layout
            LayoutCheckResult result = LayoutChecker.Check(path);
            Assert.HasCount(1, result.Problems);
            Assert.AreEqual($"{path}(1,46): warning: The image 'Images/Missing.png' does not exist.", result.Problems[0].ToString());

            string missing = Path.Combine(directory, "Missing.json");
            result = LayoutChecker.Check(missing);
            Assert.IsTrue(result.HasErrors);
            Assert.AreEqual(missing, result.Problems[0].Source);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [TestMethod]
    public void AbsoluteImagesTest()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"RGB.NET.Layout.Tool.Tests.{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            string image = Path.Combine(directory, "Device.png").Replace('\\', '/');
            File.WriteAllBytes(image, []);

            string path = Path.Combine(directory, "Layout.json");
            File.WriteAllText(path, $$"""{ "format": 2, "image": "{{image}}", "images": { "DE": "//localhost/missing/Device.png" } }""");

            // Reported even if it exists, so nothing is opened
            CollectionAssert.AreEqual(new[]
                                      {
                                          $"The image '{image}' has an absolute path and is not looked up. Use a path relative to the layout file.",
                                          "The image '//localhost/missing/Device.png' has an absolute path and is not looked up. Use a path relative to the layout file."
                                      }, LayoutChecker.Check(path).Problems.Select(x => x.Message).ToArray());
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [TestMethod]
    public void FormatTest()
    {
        Assert.AreEqual("a.json(3,4): error: Invalid", new LayoutProblem(LayoutProblemSeverity.Error, "Invalid", "a.json", 3, 4).ToString());
        Assert.AreEqual("a.json: warning: Invalid", new LayoutProblem(LayoutProblemSeverity.Warning, "Invalid", "a.json", 0, 0).ToString());
        Assert.AreEqual("warning: Invalid", new LayoutProblem(LayoutProblemSeverity.Warning, "Invalid", null, 3, 4).ToString());
    }

    [TestMethod]
    public void JsonTest()
    {
        string json = LayoutProblemJson.Write([
            new LayoutProblem(LayoutProblemSeverity.Error, "Bad \"value\"", "a.json", 3, 4),
            new LayoutProblem(LayoutProblemSeverity.Warning, "Overlaps", "a.json", 5, 6) { Kind = LayoutProblemKind.Overlap, Led = "Keyboard_A", Variant = KeyboardLayoutType.ISO }
        ]);

        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement[] problems = [.. document.RootElement.EnumerateArray()];
        Assert.HasCount(2, problems);

        Assert.AreEqual("a.json", problems[0].GetProperty("file").GetString());
        Assert.AreEqual(3, problems[0].GetProperty("line").GetInt32());
        Assert.AreEqual(4, problems[0].GetProperty("position").GetInt32());
        Assert.AreEqual("error", problems[0].GetProperty("severity").GetString());
        Assert.AreEqual("load", problems[0].GetProperty("kind").GetString());
        Assert.AreEqual("Bad \"value\"", problems[0].GetProperty("message").GetString());
        Assert.IsFalse(problems[0].TryGetProperty("led", out _));
        Assert.IsFalse(problems[0].TryGetProperty("variant", out _));

        Assert.AreEqual("warning", problems[1].GetProperty("severity").GetString());
        Assert.AreEqual("overlap", problems[1].GetProperty("kind").GetString());
        Assert.AreEqual("Keyboard_A", problems[1].GetProperty("led").GetString());
        Assert.AreEqual("ISO", problems[1].GetProperty("variant").GetString());

        Assert.AreEqual("[]", LayoutProblemJson.Write([]));
    }

    #endregion
}
