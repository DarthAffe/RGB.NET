using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Layout.Authoring;
using RGB.NET.Layout.Authoring.Kle;

namespace RGB.NET.Layout.Tool.Tests;

[TestClass]
public class KleImporterTest
{
    #region Constants

    private const float U = KleImporter.UNIT;

    #endregion

    #region Helper

    private static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Kle", name));

    private static KleImportResult Import(string text, KleImportOptions options = null) => KleImporter.Import(text, "test.json", options);

    private static DeviceLayout ImportClean(string text)
    {
        KleImportResult result = Import(text);
        Assert.IsEmpty(result.Problems, string.Join("\n", result.Problems));
        return result.Layout;
    }

    private static LedLayout Led(DeviceLayout layout, string id) => layout.Leds.Single(x => x.Id == id);

    private static void AssertBox(LedLayout led, float x, float y, float width, float height)
    {
        Assert.AreEqual(x * U, led.X, 0.001, $"{led.Id} x");
        Assert.AreEqual(y * U, led.Y, 0.001, $"{led.Id} y");
        Assert.AreEqual(width * U, led.Width, 0.001, $"{led.Id} w");
        Assert.AreEqual(height * U, led.Height, 0.001, $"{led.Id} h");
    }

    private static string[] Ids(string kle) => ImportClean(kle).Leds.Select(x => x.Id).ToArray();

    #endregion

    #region Tests

    [TestMethod]
    public void Ansi104Test()
    {
        DeviceLayout layout = ImportClean(Fixture("ANSI-104.json"));

        Assert.AreEqual("ANSI 104", layout.Name);
        Assert.AreEqual("RGB.NET", layout.Author);
        Assert.AreEqual(RGBDeviceType.Keyboard, layout.Type);
        Assert.AreEqual(22.5f * U, layout.Width, 0.001);
        Assert.AreEqual(6.5f * U, layout.Height, 0.001);

        // Every key is known, every id once
        Assert.HasCount(104, layout.Leds);
        Assert.HasCount(104, layout.Leds.Select(x => x.Id).Distinct());
        Assert.IsTrue(layout.Leds.All(x => Enum.GetNames<LedId>().Contains(x.Id) && !x.Id.StartsWith("Keyboard_Custom", StringComparison.Ordinal)));

        AssertBox(Led(layout, "Keyboard_Escape"), 0, 0, 1, 1);
        AssertBox(Led(layout, "Keyboard_F5"), 6.5f, 0, 1, 1);
        AssertBox(Led(layout, "Keyboard_PauseBreak"), 17.25f, 0, 1, 1);
        AssertBox(Led(layout, "Keyboard_Backspace"), 13, 1.5f, 2, 1);
        AssertBox(Led(layout, "Keyboard_Backslash"), 13.5f, 2.5f, 1.5f, 1);
        AssertBox(Led(layout, "Keyboard_NumPlus"), 21.5f, 2.5f, 1, 2);
        AssertBox(Led(layout, "Keyboard_Enter"), 12.75f, 3.5f, 2.25f, 1);
        AssertBox(Led(layout, "Keyboard_Num5"), 19.5f, 3.5f, 1, 1);
        AssertBox(Led(layout, "Keyboard_Num4"), 18.5f, 3.5f, 1, 1);
        AssertBox(Led(layout, "Keyboard_LeftShift"), 0, 4.5f, 2.25f, 1);
        AssertBox(Led(layout, "Keyboard_RightShift"), 12.25f, 4.5f, 2.75f, 1);
        AssertBox(Led(layout, "Keyboard_ArrowUp"), 16.25f, 4.5f, 1, 1);
        AssertBox(Led(layout, "Keyboard_NumEnter"), 21.5f, 4.5f, 1, 2);
        AssertBox(Led(layout, "Keyboard_Space"), 3.75f, 5.5f, 6.25f, 1);
        AssertBox(Led(layout, "Keyboard_RightCtrl"), 13.75f, 5.5f, 1.25f, 1);
        AssertBox(Led(layout, "Keyboard_Num0"), 18.5f, 5.5f, 2, 1);
        AssertBox(Led(layout, "Keyboard_NumPeriodAndDelete"), 20.5f, 5.5f, 1, 1);
    }

    [TestMethod]
    public void Iso105Test()
    {
        DeviceLayout layout = ImportClean(Fixture("ISO-105.json"));
        Assert.HasCount(105, layout.Leds);
        Assert.HasCount(105, layout.Leds.Select(x => x.Id).Distinct());

        // The enter covers the box of both rectangles
        LedLayout enter = Led(layout, "Keyboard_Enter");
        AssertBox(enter, 13.5f, 2.5f, 1.5f, 2);
        Assert.AreEqual(Shape.Custom, enter.Shape);
        Assert.AreEqual("M0,0 L1,0 L1,1 L0.166667,1 L0.166667,0.5 L0,0.5 Z", enter.ShapeData);

        // "|\" next to the short shift, the UK legends with additional symbols
        AssertBox(Led(layout, "Keyboard_NonUsBackslash"), 1.25f, 4.5f, 1, 1);
        AssertBox(Led(layout, "Keyboard_NonUsTilde"), 12.75f, 3.5f, 1, 1);
        AssertBox(Led(layout, "Keyboard_GraveAccentAndTilde"), 0, 1.5f, 1, 1);
        AssertBox(Led(layout, "Keyboard_2"), 2, 1.5f, 1, 1);
        AssertBox(Led(layout, "Keyboard_ApostropheAndDoubleQuote"), 11.75f, 3.5f, 1, 1);
        AssertBox(Led(layout, "Keyboard_RightAlt"), 10, 5.5f, 1.25f, 1);
        Assert.IsFalse(layout.Leds.Any(x => x.Id == "Keyboard_Backslash"));
    }

    [TestMethod]
    public void SaveTest()
    {
        DeviceLayout layout = ImportClean(Fixture("ISO-105.json"));

        using MemoryStream stream = new();
        DeviceLayoutSerializer.Save(layout, stream);
        string json = Encoding.UTF8.GetString(stream.ToArray());

        // The rows of KLE are rows again, with gaps in units
        StringAssert.Contains(json, """{ "id": "Keyboard_F5", "gap": "0.5u" }""");
        StringAssert.Contains(json, "\"row\": { \"x\": \"15.25u\", \"y\": \"2.5u\" }");
        StringAssert.Contains(json, """{ "id": "Keyboard_NumEnter", "x": "21.5u", "y": "4.5u", "h": "2u" }""");
        Assert.AreEqual(7, json.Split("\"row\"").Length - 1);

        DeviceLayout loaded = DeviceLayoutSerializer.Load(new MemoryStream(stream.ToArray()));
        for (int i = 0; i < layout.Leds.Length; i++)
        {
            LedLayout expected = layout.Leds[i];
            LedLayout actual = loaded.Leds.Single(x => x.Id == expected.Id);
            Assert.AreEqual((expected.X, expected.Y, expected.Width, expected.Height, expected.ShapeData), (actual.X, actual.Y, actual.Width, actual.Height, actual.ShapeData), expected.Id);
        }
    }

    [TestMethod]
    public void RawDataTest()
    {
        KleImportResult result = Import(Fixture("Raw.txt"));
        DeviceLayout layout = result.Layout;

        Assert.AreEqual("Raw", layout.Name);

        // The decal is skipped, LED ids and HTML legends work
        CollectionAssert.AreEqual(new[] { "Keyboard_Escape", "Logo", "Keyboard_Custom1", "Keyboard_MediaMute", "Keyboard_LeftShift", "Keyboard_RightShift", "Keyboard_Custom2" },
                                  layout.Leds.Select(x => x.Id).ToArray());
        AssertBox(Led(layout, "Logo"), 3, 0, 2, 1);

        // Placed unrotated at the origin of the rotation
        AssertBox(Led(layout, "Keyboard_LeftShift"), 5, 2, 1, 1);

        // The second rectangle above
        LedLayout big = Led(layout, "Keyboard_Custom2");
        AssertBox(big, 0, 2.5f, 1.5f, 3);
        Assert.AreEqual("M0,0.333333 L0.166667,0.333333 L0.166667,0 L0.833333,0 L0.833333,0.333333 L1,0.333333 L1,1 L0,1 Z", big.ShapeData);

        CollectionAssert.AreEqual(new[]
                                  {
                                      "test.json(2,54): warning: The key '?!' has no known legend, it is Keyboard_Custom1. Use a LED id as legend or map the legend to one.",
                                      "test.json(3,103): warning: 2 keys are rotated by 15 degrees around 5u, 2u. LEDs cannot be rotated, they are placed unrotated.",
                                      "test.json(4,58): warning: The key 'Big' has no known legend, it is Keyboard_Custom2. Use a LED id as legend or map the legend to one."
                                  }, result.Problems.Select(x => x.ToString()).ToArray());
        Assert.IsTrue(result.Problems.All(x => x.Kind == LayoutProblemKind.Import));
        Assert.AreEqual("Keyboard_Custom1", result.Problems[0].Led);
    }

    [TestMethod]
    public void LeftToRightTest()
    {
        // Pairs go from left to right, clear legends first
        CollectionAssert.AreEqual(new[] { "Keyboard_RightShift", "Keyboard_Enter", "Keyboard_LeftShift", "Keyboard_Num5", "Keyboard_5", "Keyboard_NumEnter" },
                                  Ids("""[["Shift", "Enter"], [{"x": -3}, "Shift", {"x": 5}, "5"], [{"x": 2}, "%\n5", {"x": 10}, "Enter"]]"""));
    }

    [TestMethod]
    public void DuplicateTest()
    {
        KleImportResult result = Import("""[["Esc", "Esc", ""]]""");
        CollectionAssert.AreEqual(new[] { "Keyboard_Escape", "Keyboard_Custom1", "Keyboard_Custom2" }, result.Layout.Leds.Select(x => x.Id).ToArray());
        CollectionAssert.AreEqual(new[]
                                  {
                                      "test.json(1,10): warning: The key 'Esc' is Keyboard_Escape like another key, it is Keyboard_Custom1.",
                                      "test.json(1,17): warning: The key without legend is Keyboard_Custom2. Use a LED id as legend."
                                  }, result.Problems.Select(x => x.ToString()).ToArray());

        // An empty wide key is the space bar
        CollectionAssert.AreEqual(new[] { "Keyboard_Space" }, Ids("""[[{"w": 6.25}, ""]]"""));
    }

    [TestMethod]
    public void MapTest()
    {
        KleImportOptions options = new() { Map = new Dictionary<string, string> { ["Lock\nCaps"] = "keyboard_function", ["?!"] = "Keyboard_Programmable1" } };
        KleImportResult result = Import("""[["Caps Lock", "?!", "Q"]]""", options);

        Assert.IsEmpty(result.Problems);
        CollectionAssert.AreEqual(new[] { "Keyboard_Function", "Keyboard_Programmable1", "Keyboard_Q" }, result.Layout.Leds.Select(x => x.Id).ToArray());

        KleImportResult invalid = Import("""[["Q"]]""", new KleImportOptions { Map = new Dictionary<string, string> { ["Q"] = "Keyboard_Escap" } });
        Assert.IsNull(invalid.Layout);
        Assert.AreEqual("test.json: error: The map has 'Keyboard_Escap' for 'Q', which is not a LED id. Did you mean 'Keyboard_Escape'?", invalid.Problems.Single().ToString());
    }

    [TestMethod]
    public void OptionsTest()
    {
        DeviceLayout layout = Import("""[["Q"]]""", new KleImportOptions { Vendor = "RGB.NET", Model = "Test" }).Layout;
        Assert.AreEqual(("Test", "RGB.NET", "Test"), (layout.Name, layout.Vendor, layout.Model));
    }

    [TestMethod]
    [DataRow("""[["Q",""", "test.json(1,7): error: Expected a value, the file ends.")]
    [DataRow("""[["Q", ]""", "test.json(1,9): error: Expected ',', the file ends.")]
    [DataRow("""[["Q" "W"]]""", "test.json(1,7): error: Expected ',', not '\"'.")]
    [DataRow("""[["Q", {"w": "2"}, "W"]]""", "test.json(1,14): error: Expected a number.")]
    [DataRow("""[["Q", {"w": 0}, "W"]]""", "test.json(1,14): error: Expected a size larger than 0.")]
    [DataRow("""[["Q", 5]]""", "test.json(1,8): error: Expected a key legend or an object with properties of the next key.")]
    [DataRow("""[["Q"], {"name": "x"}]""", "test.json(1,9): error: Expected a row of keys, the properties of the keyboard can only be first.")]
    [DataRow("""{ "format": 2 }""", "test.json(1,1): error: Expected rows of keys like [\"Esc\", \"F1\"].")]
    [DataRow("""[[{"x": 1}]]""", "test.json: error: The file has no keys.")]
    [DataRow("", "test.json(1,1): error: The file is empty.")]
    [DataRow("""[["Q\u00"]]""", "test.json(1,5): error: Invalid \\u escape in a string.")]
    public void ErrorsTest(string kle, string error)
    {
        KleImportResult result = Import(kle);
        Assert.IsTrue(result.HasErrors);
        Assert.IsNull(result.Layout);
        Assert.AreEqual(error, result.Problems.Single().ToString());
    }

    [TestMethod]
    public void DeepNestingTest()
    {
        // Would overflow the stack without a limit
        Assert.AreEqual("test.json(1,65): error: The values are nested deeper than 64 levels.", Import(new string('[', 200_000)).Problems.Single().ToString());
        Assert.AreEqual("test.json(1,193): error: The values are nested deeper than 64 levels.", Import(string.Concat(Enumerable.Repeat("{a:", 100_000))).Problems.Single().ToString());

        // Closed levels count no more
        KleImportResult result = Import("[[" + string.Concat(Enumerable.Repeat("""{"w": 1}, """, 100)) + "\"Q\"]]");
        Assert.IsFalse(result.HasErrors, string.Join("\n", result.Problems));
    }

    [TestMethod]
    public void IsKleTest()
    {
        Assert.IsTrue(KleImporter.IsKle(Fixture("ANSI-104.json")));
        Assert.IsTrue(KleImporter.IsKle(Fixture("Raw.txt")));
        Assert.IsTrue(KleImporter.IsKle("""["Esc", "F1"]"""));

        Assert.IsFalse(KleImporter.IsKle("""{ "format": 2, "leds": [] }"""));
        Assert.IsFalse(KleImporter.IsKle("<Device></Device>"));
        Assert.IsFalse(KleImporter.IsKle(""));
    }

    [TestMethod]
    public void LegendsTest()
    {
        // Every id of the table exists, the table is built without duplicates
        foreach (string id in KleLegends.Documented.SelectMany(x => x.Ids))
            Assert.IsTrue(Enum.GetNames<LedId>().Contains(id), id);

        // Additional legends, a letter wins over a numpad layer
        CollectionAssert.AreEqual(new[] { "Keyboard_U", "Keyboard_PrintScreen", "Keyboard_Q", "Keyboard_CapsLock" },
                                  Ids("""[["U\n7", "PrintScr\nSysReq", "Q\n\n@", "Caps Lock\n⇪"]]"""));

        // JIS and KS keys
        CollectionAssert.AreEqual(new[] { "Keyboard_International3", "Keyboard_International5", "Keyboard_International4", "Keyboard_International2", "Keyboard_Lang1" },
                                  Ids("""[["|\n¥", "無変換", "Henkan", "カタカナ\nひらがな", "한/영"]]"""));

        Assert.AreEqual("caps lock", KleLegends.Normalize("<b>Caps</b>\n\nLOCK"));
        Assert.AreEqual("& 7", KleLegends.Normalize("&amp;\n7"));
        Assert.AreEqual("", KleLegends.Normalize("<i class='kb kb-Arrows-Up'></i>"));
    }

    #endregion
}
