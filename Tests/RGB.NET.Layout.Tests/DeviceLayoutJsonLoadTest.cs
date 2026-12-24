using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;

namespace RGB.NET.Layout.Tests;

[TestClass]
public class DeviceLayoutJsonLoadTest
{
    #region Helper

    private static string LayoutPath(string name) => Path.Combine(AppContext.BaseDirectory, "Layouts", name);

    private static DeviceLayout Load(string json, string sourceName = "test.json")
    {
        using MemoryStream stream = new(Encoding.UTF8.GetBytes(json));
        return DeviceLayoutSerializer.Load(stream, sourceName);
    }

    // Wraps the entries into a layout with a unit of 20mm
    private static DeviceLayout LoadLeds(string leds) => Load($$"""{ "format": 2, "unit": 20, "leds": [ {{leds}} ] }""");

    private static LayoutError LoadError(string json)
        => Assert.ThrowsExactly<LayoutException>(() => Load(json)).Error;

    private static LayoutError LoadLedsError(string leds)
        => Assert.ThrowsExactly<LayoutException>(() => LoadLeds(leds)).Error;

    private static (float X, float Y, float Width, float Height) Bounds(LedLayout led) => (led.X, led.Y, led.Width, led.Height);

    #endregion

    #region Files

    [TestMethod]
    public void LoadFileTest()
    {
        DeviceLayout layout = DeviceLayoutSerializer.Load(LayoutPath("Keyboard.json"));

        Assert.AreEqual(LayoutPath("Keyboard.json"), layout.Source);
        Assert.AreEqual("Test Keyboard", layout.Name);
        Assert.AreEqual("Hand-written keyboard layout for the layout tests", layout.Description);
        Assert.AreEqual("RGB.NET", layout.Author);
        Assert.AreEqual("RGB.NET", layout.Vendor);
        Assert.AreEqual("Test Keyboard", layout.Model);
        CollectionAssert.AreEqual(new[] { "Test Keyboard Wireless" }, layout.Models.ToArray());
        Assert.AreEqual(RGBDeviceType.Keyboard, layout.Type);
        Assert.AreEqual(Shape.Rectangle, layout.Shape);
        Assert.AreEqual(new Size(20, 20), layout.Unit);
        Assert.AreEqual(100, layout.Width);
        Assert.AreEqual(60, layout.Height);
        Assert.AreEqual("Keyboard.png", layout.Image);
        Assert.AreEqual("Keyboard_White.png", layout.Images["White"]);

        JsonElement data = Assert.IsInstanceOfType<JsonElement>(layout.CustomData);
        Assert.AreEqual("Key", data.GetProperty("Lighting").GetString());
        Assert.AreEqual(2, data.GetProperty("Zones").GetArrayLength());

        string[] ids = ["Keyboard_Escape", "Keyboard_F1", "Keyboard_F2", "Keyboard_1", "Keyboard_2", "Keyboard_Backspace", "Keyboard_Programmable1", "Keyboard_Programmable2", "Keyboard_Enter"];
        CollectionAssert.AreEqual(ids, layout.Leds.Select(x => x.Id).ToArray());

        (float, float, float, float)[] bounds = [(5, 5, 20, 20), (35, 5, 20, 20), (56, 5, 20, 20), (5, 30, 20, 20), (25, 30, 20, 20), (50, 30, 40, 20), (-10, 0, 8, 8), (-10, 10, 8, 8), (80, 50, 25, 40)];
        for (int i = 0; i < bounds.Length; i++)
            Assert.AreEqual(bounds[i], Bounds(layout.Leds[i]), layout.Leds[i].Id);

        Assert.AreEqual("Escape.png", layout.Leds[0].Image);
        Assert.IsEmpty(layout.Leds[0].Images);
        Assert.IsNull(layout.Leds[0].CustomData);
        Assert.AreEqual("2_DE.png", layout.Leds[4].Images["DE"]);
        Assert.AreEqual("2_US.png", layout.Leds[4].Images["US"]);
        Assert.AreEqual(Shape.Circle, layout.Leds[6].Shape);
        Assert.AreEqual(Shape.Custom, layout.Leds[8].Shape);
        Assert.AreEqual("M 0,0 L 1,0 L 1,1 L 0.25,1 L 0.25,0.5 L 0,0.5 Z", layout.Leds[8].ShapeData);
        Assert.AreEqual("test", ((JsonElement)layout.Leds[8].CustomData!).GetProperty("Note").GetString());

        LayoutVariant iso = layout.Variants[KeyboardLayoutType.ISO];
        CollectionAssert.AreEqual(new[] { "Keyboard_F2" }, iso.RemovedLeds.ToArray());
        CollectionAssert.AreEqual(new[] { "Keyboard_Backspace", "Keyboard_NonUsBackslash" }, iso.Leds.Select(x => x.Id).ToArray());
        Assert.AreEqual((45f, 30f, 20f, 20f), Bounds(iso.Leds[0]));
        Assert.AreEqual((65f, 30f, 20f, 20f), Bounds(iso.Leds[1]));

        DeviceLayout isoLayout = layout.GetVariant(KeyboardLayoutType.ISO);
        Assert.AreEqual("Keyboard_F1,Keyboard_1,Keyboard_2,Keyboard_Backspace,Keyboard_Programmable1,Keyboard_Programmable2,Keyboard_Enter,Keyboard_NonUsBackslash",
                        string.Join(",", isoLayout.Leds.Skip(1).Select(x => x.Id)));
    }

    [TestMethod]
    public void LoadInvalidFileTest()
    {
        string path = LayoutPath("Invalid.json");

        Assert.IsFalse(DeviceLayoutSerializer.TryLoad(path, out DeviceLayout layout, out LayoutError error));
        Assert.IsNull(layout);
        Assert.AreEqual(path, error.Source);
        Assert.AreEqual(6, error.Line);
        Assert.AreEqual(45, error.Position);
        Assert.AreEqual("Unknown property 'wdth' in a LED entry. Did you mean 'w'?", error.Message);
    }

    [TestMethod]
    public void XmlIsStillLoadedTest()
    {
        Assert.AreEqual("Test Keyboard", DeviceLayoutSerializer.Load(LayoutPath("Keyboard.xml")).Name);
        Assert.AreEqual(1, Load("""  <Device><Leds><Led Id="Led1" /></Leds></Device>""").Leds.Length);
    }

    #endregion

    #region Values

    [TestMethod]
    public void DefaultsTest()
    {
        DeviceLayout layout = Load("""{ "format": 2 }""");

        Assert.AreEqual("test.json", layout.Source);
        Assert.IsNull(layout.Name);
        Assert.AreEqual(RGBDeviceType.None, layout.Type);
        Assert.AreEqual(Shape.Rectangle, layout.Shape);
        Assert.IsNull(layout.ShapeData);
        Assert.AreEqual((0f, 0f), (layout.Width, layout.Height));
        Assert.AreEqual(new Size(19.05f, 19.05f), layout.Unit);
        Assert.IsNull(layout.Image);
        Assert.IsEmpty(layout.Images);
        Assert.IsNull(layout.CustomData);
        Assert.IsTrue(layout.Models.IsEmpty);
        Assert.IsTrue(layout.UsbIds.IsEmpty);
        Assert.IsTrue(layout.Leds.IsEmpty);
        Assert.IsEmpty(layout.Variants);
    }

    [TestMethod]
    public void DefaultUnitTest()
    {
        DeviceLayout layout = Load("""{ "format": 2, "w": "2u", "leds": [ { "id": "Keyboard_A", "x": "1.5u", "y": "-0.25u" } ] }""");

        // The unit is the float 19.05f, which is a bit smaller than 19.05
        Assert.AreEqual(new Size(19.05f, 19.05f), layout.Unit);
        Assert.AreEqual((float)(2 * 19.05f), layout.Width);
        Assert.AreEqual(((float)(1.5 * 19.05f), (float)(-0.25 * 19.05f), 19.05f, 19.05f), Bounds(layout.Leds[0]));
    }

    [TestMethod]
    public void UnitTest()
    {
        DeviceLayout layout = Load("""{ "format": 2, "unit": [ 10, 5 ], "w": "3u", "h": "3u", "leds": [ { "id": "Led1", "x": "1u", "y": "1u", "w": "2u", "h": "2u" } ] }""");

        Assert.AreEqual(new Size(10, 5), layout.Unit);
        Assert.AreEqual((30f, 15f), (layout.Width, layout.Height));
        Assert.AreEqual((10f, 5f, 20f, 10f), Bounds(layout.Leds[0]));
    }

    [TestMethod]
    public void UnitAfterLedsTest()
    {
        DeviceLayout layout = Load("""{ "format": 2, "leds": [ { "id": "Led1", "x": 0, "y": 0, "w": "2u" } ], "unit": 10 }""");

        Assert.AreEqual(20, layout.Leds[0].Width);
    }

    [TestMethod]
    [DataRow("12.5", 12.5f)]
    [DataRow("-3", -3f)]
    [DataRow("1e1", 10f)]
    [DataRow("\"1u\"", 20f)]
    [DataRow("\"1.25u\"", 25f)]
    [DataRow("\".5u\"", 10f)]
    [DataRow("\"-0.5u\"", -10f)]
    [DataRow("\"+2u\"", 40f)]
    public void LengthTest(string x, float expected)
    {
        DeviceLayout layout = LoadLeds($$"""{ "id": "Led1", "x": {{x}}, "y": 0 }""");

        Assert.AreEqual(expected, layout.Leds[0].X);
    }

    [TestMethod]
    public void SingleLedTest()
    {
        DeviceLayout layout = LoadLeds("""
                                       { "id": "Led1", "x": 1, "y": 2 },
                                       { "id": "Led2", "x": 3, "y": 4, "w": 5, "h": 6, "shape": "Circle" }
                                       """);

        Assert.AreEqual((1f, 2f, 20f, 20f), Bounds(layout.Leds[0]));
        Assert.AreEqual(Shape.Rectangle, layout.Leds[0].Shape);
        Assert.AreEqual((3f, 4f, 5f, 6f), Bounds(layout.Leds[1]));
        Assert.AreEqual(Shape.Circle, layout.Leds[1].Shape);
    }

    [TestMethod]
    public void RowTest()
    {
        DeviceLayout layout = LoadLeds("""
                                       {
                                         "row": { "x": 10, "y": 5 },
                                         "leds": [ { "id": "Led1", "gap": 1 }, "Led2", { "id": "Led3", "gap": "0.5u", "w": "2u", "h": "2u" }, "Led4" ],
                                         "gap": 2,
                                         "h": 8
                                       }
                                       """);

        // The gap of the group is only between LEDs, the first LED is moved by its own gap. The LEDs are aligned at the top.
        (float, float, float, float)[] bounds = [(11, 5, 20, 8), (33, 5, 20, 8), (63, 5, 40, 40), (105, 5, 20, 8)];
        for (int i = 0; i < bounds.Length; i++)
            Assert.AreEqual(bounds[i], Bounds(layout.Leds[i]), layout.Leds[i].Id);
    }

    [TestMethod]
    public void ColumnTest()
    {
        DeviceLayout layout = LoadLeds("""
                                       { "column": { "x": 10, "y": "1u" }, "leds": [ "Led1", { "id": "Led2", "h": 5, "w": 3 }, "Led3" ], "w": 10, "gap": -1 }
                                       """);

        (float, float, float, float)[] bounds = [(10, 20, 10, 20), (10, 39, 3, 5), (10, 43, 10, 20)];
        for (int i = 0; i < bounds.Length; i++)
            Assert.AreEqual(bounds[i], Bounds(layout.Leds[i]), layout.Leds[i].Id);
    }

    [TestMethod]
    public void FirstAndCountTest()
    {
        DeviceLayout layout = LoadLeds("""
                                       { "row": { "x": 0, "y": 0 }, "first": "ledstripe9", "count": 3, "w": 5, "gap": 1 },
                                       { "column": { "x": 0, "y": 10 }, "first": "Keyboard_F11", "count": 2 }
                                       """);

        // The ids are written like in LedId and count across the number of digits
        CollectionAssert.AreEqual(new[] { "LedStripe9", "LedStripe10", "LedStripe11", "Keyboard_F11", "Keyboard_F12" }, layout.Leds.Select(x => x.Id).ToArray());

        (float, float, float, float)[] bounds = [(0, 0, 5, 20), (6, 0, 5, 20), (12, 0, 5, 20), (0, 10, 20, 20), (0, 30, 20, 20)];
        for (int i = 0; i < bounds.Length; i++)
            Assert.AreEqual(bounds[i], Bounds(layout.Leds[i]), layout.Leds[i].Id);
    }

    [TestMethod]
    [DataRow("Rows", new[] { 0, 0, 1, 0, 2, 0, 0, 1, 1, 1, 2, 1 })]
    [DataRow("Columns", new[] { 0, 0, 0, 1, 1, 0, 1, 1, 2, 0, 2, 1 })]
    [DataRow("SnakeRows", new[] { 0, 0, 1, 0, 2, 0, 2, 1, 1, 1, 0, 1 })]
    [DataRow("SnakeColumns", new[] { 0, 0, 0, 1, 1, 1, 1, 0, 2, 0, 2, 1 })]
    public void GridOrderTest(string order, int[] cells)
    {
        DeviceLayout layout = LoadLeds($$"""
                                         { "grid": { "x": 5, "y": "1u", "columns": 3, "rows": 2, "pitch": [ 10, 12 ], "order": "{{order}}" }, "first": "LedMatrix1", "w": 8, "h": 8 }
                                         """);

        // Without 'count' every cell gets a LED
        Assert.HasCount(6, layout.Leds);
        for (int i = 0; i < 6; i++)
        {
            Assert.AreEqual($"LedMatrix{i + 1}", layout.Leds[i].Id);
            Assert.AreEqual((5f + (cells[i * 2] * 10), 20f + (cells[(i * 2) + 1] * 12), 8f, 8f), Bounds(layout.Leds[i]), layout.Leds[i].Id);
        }
    }

    [TestMethod]
    public void GridDefaultsTest()
    {
        DeviceLayout layout = LoadLeds("""
                                       { "grid": { "x": 0, "y": 0, "columns": 2, "rows": 2 }, "leds": [ "Led1", { "id": "Led2", "w": 3, "shape": "Circle" }, "Led3" ], "w": 5 },
                                       { "grid": { "x": 0, "y": 100, "columns": 4, "rows": 4, "pitch": "1u" }, "first": "Fan1", "count": 5 }
                                       """);

        // The cells are as big as the LEDs of the group, a LED with its own size stays at the corner of its cell
        (float, float, float, float)[] bounds = [(0, 0, 5, 20), (5, 0, 3, 20), (0, 20, 5, 20), (0, 100, 20, 20), (20, 100, 20, 20), (40, 100, 20, 20), (60, 100, 20, 20), (0, 120, 20, 20)];
        for (int i = 0; i < bounds.Length; i++)
            Assert.AreEqual(bounds[i], Bounds(layout.Leds[i]), layout.Leds[i].Id);

        Assert.AreEqual(Shape.Circle, layout.Leds[1].Shape);
    }

    [TestMethod]
    [DataRow("""{ "x": 50, "y": 50, "radius": 10 }""", new float[] { 48, 38, 58, 48, 48, 58, 38, 48 })]
    [DataRow("""{ "x": 50, "y": 50, "radius": 10, "direction": "Counterclockwise" }""", new float[] { 48, 38, 38, 48, 48, 58, 58, 48 })]
    [DataRow("""{ "x": 50, "y": 50, "radius": 10, "start": 90 }""", new float[] { 58, 48, 48, 58, 38, 48, 48, 38 })]
    [DataRow("""{ "x": 50, "y": 50, "radius": "0.5u", "start": -90, "span": 180 }""", new float[] { 38, 48, 43, 39.339746f, 53, 39.339746f, 58, 48 })]
    public void RingTest(string ring, float[] positions)
    {
        DeviceLayout layout = LoadLeds($$"""{ "ring": {{ring}}, "first": "Fan1", "count": 4, "w": 4, "h": 4, "shape": "Circle" }""");

        // On a full ring the LEDs are spread evenly, on an arc the last one is at its end. The LEDs are centered on the ring.
        for (int i = 0; i < 4; i++)
        {
            Assert.AreEqual(positions[i * 2], layout.Leds[i].X, 0.00001f, layout.Leds[i].Id);
            Assert.AreEqual(positions[(i * 2) + 1], layout.Leds[i].Y, 0.00001f, layout.Leds[i].Id);
            Assert.AreEqual((4f, 4f), (layout.Leds[i].Width, layout.Leds[i].Height));
            Assert.AreEqual(Shape.Circle, layout.Leds[i].Shape);
        }
    }

    [TestMethod]
    public void RingIsExactAtRightAnglesTest()
    {
        DeviceLayout layout = LoadLeds("""{ "ring": { "x": 3, "y": 3, "radius": 30 }, "first": "Fan1", "count": 4, "w": 6, "h": 6 }""");

        (float, float, float, float)[] bounds = [(0, -30, 6, 6), (30, 0, 6, 6), (0, 30, 6, 6), (-30, 0, 6, 6)];
        for (int i = 0; i < bounds.Length; i++)
            Assert.AreEqual(bounds[i], Bounds(layout.Leds[i]), layout.Leds[i].Id);
    }

    [TestMethod]
    public void GeneratedLedsInVariantTest()
    {
        DeviceLayout layout = Load("""
                                   {
                                     "format": 2,
                                     "leds": [ { "row": { "x": 0, "y": 0 }, "first": "Keyboard_Programmable1", "count": 3 } ],
                                     "variants": { "ISO": { "leds": [ { "column": { "x": 0, "y": 0 }, "first": "Keyboard_Programmable2", "count": 2 } ] } }
                                   }
                                   """);

        LayoutVariant variant = layout.Variants[KeyboardLayoutType.ISO];
        CollectionAssert.AreEqual(new[] { "Keyboard_Programmable2", "Keyboard_Programmable3" }, variant.Leds.Select(x => x.Id).ToArray());
        Assert.AreEqual(19.05f, variant.Leds[1].Y);
    }

    [TestMethod]
    public void RowAddsUpLikeFloatsTest()
    {
        string ids = string.Join(", ", Enumerable.Range(1, 100).Select(x => $"\"LedStripe{x}\""));
        DeviceLayout layout = Load($$"""{ "format": 2, "leds": [ { "row": { "x": 0, "y": 0 }, "gap": "0.1u", "leds": [ {{ids}} ] } ] }""");

        // Like code that places each LED after the one before it, the drift of float sums is far below 0.01mm
        float x = 0;
        for (int i = 0; i < 100; i++)
        {
            Assert.AreEqual(x, layout.Leds[i].X, layout.Leds[i].Id);
            x = (x + 19.05f) + (float)(0.1 * 19.05f);
        }

        Assert.AreEqual(1885.95 + (99 * 1.905), layout.Leds[99].X, 0.01);
    }

    [TestMethod]
    public void GroupDefaultsTest()
    {
        DeviceLayout layout = LoadLeds("""
                                       { "row": { "x": 0, "y": 0 }, "leds": [ "Led1", { "id": "Led2", "shape": "Rectangle" }, { "id": "Led3", "image": "3.png", "data": 3 } ], "shape": "Circle", "w": 5 }
                                       """);

        Assert.AreEqual(Shape.Circle, layout.Leds[0].Shape);
        Assert.AreEqual(Shape.Rectangle, layout.Leds[1].Shape);
        Assert.AreEqual(Shape.Circle, layout.Leds[2].Shape);
        Assert.AreEqual(5, layout.Leds[2].Width);
        Assert.AreEqual("3.png", layout.Leds[2].Image);
        Assert.AreEqual(3, ((JsonElement)layout.Leds[2].CustomData!).GetInt32());
    }

    [TestMethod]
    [DataRow("Rectangle", Shape.Rectangle, null)]
    [DataRow("Circle", Shape.Circle, null)]
    [DataRow("M 0,0 L 1,1 Z", Shape.Custom, "M 0,0 L 1,1 Z")]
    [DataRow(" m0,0 l1,1 z", Shape.Custom, " m0,0 l1,1 z")]
    public void ShapeTest(string value, Shape expectedShape, string expectedData)
    {
        DeviceLayout layout = Load($$"""{ "format": 2, "shape": "{{value}}", "leds": [ { "id": "Led1", "x": 0, "y": 0, "shape": "{{value}}" } ] }""");

        Assert.AreEqual((expectedShape, expectedData), (layout.Shape, layout.ShapeData));
        Assert.AreEqual((expectedShape, expectedData), (layout.Leds[0].Shape, layout.Leds[0].ShapeData));
    }

    [TestMethod]
    public void DeviceTypesTest()
    {
        Assert.AreEqual(RGBDeviceType.Mouse, Load("""{ "format": 2, "type": "Mouse" }""").Type);
        Assert.AreEqual(RGBDeviceType.Keyboard | RGBDeviceType.Mousepad, Load("""{ "format": 2, "type": [ "Keyboard", "Mousepad" ] }""").Type);
    }

    [TestMethod]
    public void CustomDataTest()
    {
        DeviceLayout layout = Load("""
                                   {
                                     "format": 2,
                                     // Anything goes in data, even unknown names
                                     "data": { "anything": [ 1, "two", { "three": null } ] },
                                     "leds": [ { "id": "Led1", "x": 0, "y": 0, "data": "text" } ]
                                   }
                                   """);

        JsonElement data = (JsonElement)layout.CustomData!;
        Assert.AreEqual("two", data.GetProperty("anything")[1].GetString());
        Assert.AreEqual(JsonValueKind.Null, data.GetProperty("anything")[2].GetProperty("three").ValueKind);
        Assert.AreEqual("text", ((JsonElement)layout.Leds[0].CustomData!).GetString());
    }

    [TestMethod]
    public void EscapedCustomDataTest()
    {
        DeviceLayout layout = Load("""{ "format": 2, "data": { "\u0041": [ "\uD83D\uDE00", 1, true, null, {} ], "b": "\n" }, "name": "Test" }""");

        JsonElement data = (JsonElement)layout.CustomData!;
        Assert.AreEqual("\uD83D\uDE00", data.GetProperty("A")[0].GetString());
        Assert.AreEqual("\n", data.GetProperty("b").GetString());
        Assert.AreEqual("Test", layout.Name);
    }

    [TestMethod]
    public void CommentsAndTrailingCommasTest()
    {
        DeviceLayout layout = Load("""
                                   // A comment before the layout
                                   /* and a block comment */
                                   {
                                     "format": 2, // after a value
                                     "leds": [ { "id": "Led1", "x": 0, "y": 0, }, ],
                                   }
                                   // and one after it
                                   """);

        Assert.AreEqual(1, layout.Leds.Length);
    }

    [TestMethod]
    public void ByteOrderMarkTest()
    {
        byte[] json = [0xEF, 0xBB, 0xBF, .. """{ "format": 2, "name": "Ä" }"""u8];
        using MemoryStream stream = new(json);

        Assert.AreEqual("Ä", DeviceLayoutSerializer.Load(stream).Name);
    }

    [TestMethod]
    public void UnknownLedIdTest()
    {
        // Layouts with ids of newer versions still load, the LEDs are skipped when the layout is applied
        DeviceLayout layout = LoadLeds("""{ "id": "Keyboard_Future", "x": 0, "y": 0 }""");

        Assert.AreEqual("Keyboard_Future", layout.Leds[0].Id);
        Assert.IsNull(layout.Leds[0].LedId);
    }

    [TestMethod]
    public void VariantImagesTest()
    {
        DeviceLayout layout = Load("""
                                   {
                                     "format": 2,
                                     "image": "K1-ANSI.png",
                                     "images": { "White": "K1-ANSI-White.png" },
                                     "leds": [ { "id": "Keyboard_A", "x": 0, "y": 0 } ],
                                     "variants": {
                                       "ISO": { "image": "K1-ISO.png" },
                                       "JIS": { "images": { "White": "K1-JIS-White.png" }, "remove": [ "Keyboard_A" ] }
                                     }
                                   }
                                   """);

        // A variant only changing the image is fine, image and images are replaced together
        Assert.AreEqual("K1-ISO.png", layout.Variants[KeyboardLayoutType.ISO].Image);
        DeviceLayout iso = layout.GetVariant(KeyboardLayoutType.ISO);
        Assert.AreEqual("K1-ISO.png", iso.Image);
        Assert.IsEmpty(iso.Images);

        DeviceLayout jis = layout.GetVariant(KeyboardLayoutType.JIS);
        Assert.IsNull(jis.Image);
        Assert.AreEqual("K1-JIS-White.png", jis.Images["White"]);
        Assert.IsEmpty(jis.Leds);

        DeviceLayout ansi = layout.GetVariant(KeyboardLayoutType.ANSI);
        Assert.AreEqual("K1-ANSI.png", ansi.Image);
        Assert.AreEqual("K1-ANSI-White.png", ansi.Images["White"]);
    }

    [TestMethod]
    public void VariantsTest()
    {
        DeviceLayout layout = Load("""
                                   {
                                     "format": 2,
                                     "unit": 10,
                                     "leds": [ { "row": { "x": 0, "y": 0 }, "leds": [ "Keyboard_A", "Keyboard_B", "Keyboard_C" ] } ],
                                     "variants": {
                                       "ANSI": { "remove": [ "keyboard_b" ] },
                                       "JIS": { "leds": [ { "row": { "x": 0, "y": "1u" }, "leds": [ "Keyboard_B", "Keyboard_D" ] } ] }
                                     }
                                   }
                                   """);

        Assert.HasCount(2, layout.Variants);
        Assert.AreEqual("Keyboard_A,Keyboard_C", string.Join(",", layout.GetVariant(KeyboardLayoutType.ANSI).Leds.Select(x => x.Id)));

        DeviceLayout jis = layout.GetVariant(KeyboardLayoutType.JIS);
        Assert.AreEqual("Keyboard_A,Keyboard_B,Keyboard_C,Keyboard_D", string.Join(",", jis.Leds.Select(x => x.Id)));
        Assert.AreEqual((0f, 10f), (jis.Leds[1].X, jis.Leds[1].Y));
        Assert.AreEqual((10f, 10f), (jis.Leds[3].X, jis.Leds[3].Y));
    }

    #endregion

    #region Errors

    [TestMethod]
    [DataRow("", "The layout is empty.")]
    [DataRow(" \r\n ", "The layout is empty.")]
    [DataRow("[]", "The layout has to be a JSON object.")]
    [DataRow("{ }", "The layout has no 'format'. Add \"format\": 2.")]
    [DataRow("""{ "format": "2" }""", "'format' has to be 2.")]
    [DataRow("""{ "format": 1 }""", "'format' has to be 2.")]
    [DataRow("""{ "format": 2.5 }""", "'format' has to be 2.")]
    [DataRow("""{ "format": 3 }""", "The layout has the format 3, but this version of RGB.NET only reads format 2. Update RGB.NET to load it.")]
    public void FormatTest(string json, string expectedMessage)
    {
        Assert.AreEqual(expectedMessage, LoadError(json).Message);
    }

    [TestMethod]
    public void NewerFormatWinsOverUnknownPropertiesTest()
    {
        LayoutError error = LoadError("""{ "newThing": 1, "format": 3 }""");

        Assert.StartsWith("The layout has the format 3", error.Message);
        Assert.AreEqual((1, 28), (error.Line, error.Position));
    }

    [TestMethod]
    public void MalformedJsonTest()
    {
        LayoutError error = LoadError("""
                                      {
                                        "format": 2,
                                        "name": "Test"
                                        "author": "Test"
                                      }
                                      """);

        Assert.AreEqual("test.json", error.Source);
        Assert.AreEqual(4, error.Line);
        Assert.AreEqual(3, error.Position);
        Assert.DoesNotContain("LineNumber", error.Message);
    }

    [TestMethod]
    public void ContentAfterTheLayoutTest()
    {
        LayoutError error = LoadError("""{ "format": 2 } { }""");

        Assert.AreEqual((1, 17), (error.Line, error.Position));
    }

    [TestMethod]
    public void InvalidUtf8Test()
    {
        // A file saved as Latin-1, 0xFC is 'ü'
        byte[] json = [.. "{\n  \"format\": 2,\n  \"name\": \"F"u8, 0xFC, .. "r\"\n}"u8];
        LayoutError error = Assert.ThrowsExactly<LayoutException>(() => DeviceLayoutSerializer.Load(new MemoryStream(json), "test.json")).Error;

        Assert.AreEqual((3, 13), (error.Line, error.Position));
        Assert.Contains("UTF-8", error.Message);
    }

    [TestMethod]
    [DataRow("""{ "format": 2, "name": "\uD800" }""", 1, 24)]
    [DataRow("""{ "format": 2, "unit": 20, "leds": [ { "id": "Led1", "x": "\uDC00u" } ] }""", 1, 59)]
    [DataRow("""{ "format": 2, "images": { "\uD83D": "a.png" } }""", 1, 28)]
    [DataRow("""{ "format": 2, "type": [ "\uD800" ] }""", 1, 26)]
    [DataRow("""{ "format": 2, "data": "\uD800" }""", 1, 24)]
    [DataRow("""{ "format": 2, "data": { "\u0041": 1, "b": [ {}, "\uDC00" ] } }""", 1, 50)]
    [DataRow("""{ "format": 2, "data": { "\uD83D": 1 } }""", 1, 26)]
    [DataRow("""{ "format": 2, "leds": [ { "id": "Led1", "x": 0, "y": 0, "data": [ "\uD800" ] } ] }""", 1, 68)]
    public void InvalidEscapeTest(string json, int line, int position)
    {
        LayoutError error = LoadError(json);

        Assert.AreEqual((line, position), (error.Line, error.Position));
        Assert.Contains("\\u", error.Message);
    }

    [TestMethod]
    public void TryLoadInvalidTextTest()
    {
        string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllBytes(path, [.. "{ \"format\": 2, \"name\": \""u8, 0xFC, .. "\" }"u8]);

            Assert.IsFalse(DeviceLayoutSerializer.TryLoad(path, out DeviceLayout layout, out LayoutError error));
            Assert.IsNull(layout);
            Assert.AreEqual(path, error.Source);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public void PositionCountsCharactersTest()
    {
        LayoutError error = LoadError("""{ "format": 2, "name": "ÄÖÜ", "nme": "" }""");

        Assert.AreEqual((1, 31), (error.Line, error.Position));
    }

    [TestMethod]
    [DataRow("""{ "format": 2, "nmae": "Test" }""", "Unknown property 'nmae' in the layout. Did you mean 'name'?")]
    [DataRow("""{ "format": 2, "width": 10 }""", "Unknown property 'width' in the layout. Did you mean 'w'?")]
    [DataRow("""{ "format": 2, "Leds": [] }""", "Unknown property 'Leds' in the layout. Did you mean 'leds'?")]
    [DataRow("""{ "format": 2, "lighting": "Key" }""", "Unknown property 'lighting' in the layout.")]
    [DataRow("""{ "format": 2, "leds": [ { "Id": "Led1", "x": 0, "y": 0 } ] }""", "Unknown property 'Id' in a LED entry. Did you mean 'id'?")]
    [DataRow("""{ "format": 2, "leds": [ { "colum": { "x": 0, "y": 0 }, "leds": [ "Led1" ] } ] }""", "Unknown property 'colum' in a LED entry. Did you mean 'column'?")]
    [DataRow("""{ "format": 2, "leds": [ { "row": { "x": 0, "y": 0, "z": 0 }, "leds": [ "Led1" ] } ] }""", "Unknown property 'z' in 'row'.")]
    [DataRow("""{ "format": 2, "leds": [ { "row": { "x": 0, "y": 0 }, "leds": [ { "id": "Led1", "height": 5 } ] } ] }""", "Unknown property 'height' in a LED of a group. Did you mean 'h'?")]
    [DataRow("""{ "format": 2, "variants": { "ISO": { "remve": [] } } }""", "Unknown property 'remve' in the variant 'ISO'. Did you mean 'remove'?")]
    [DataRow("""{ "format": 2, "name": "A", "name": "B" }""", "The property 'name' is defined more than once.")]
    public void UnknownPropertyTest(string json, string expectedMessage)
    {
        Assert.AreEqual(expectedMessage, LoadError(json).Message);
    }

    [TestMethod]
    public void UnknownPropertyPositionTest()
    {
        LayoutError error = LoadError("""
                                      {
                                        "format": 2,
                                        "leds": [
                                          { "id": "Led1", "x": 0, "y": 0, "colour": "red" }
                                        ]
                                      }
                                      """);

        Assert.AreEqual((4, 37), (error.Line, error.Position));
    }

    [TestMethod]
    public void UsbIdsTest()
    {
        DeviceLayout layout = Load("""{ "format": 2, "usbIds": [ "1532:0257", "046d:c33c" ] }""");

        CollectionAssert.AreEqual(new[] { new UsbId(0x1532, 0x0257), new UsbId(0x046D, 0xC33C) }, layout.UsbIds.ToArray());
    }

    [TestMethod]
    public void DuplicateUsbIdTest()
    {
        LayoutError error = LoadError("""
                                      {
                                        "format": 2,
                                        "usbIds": [ "1532:025a", "1532:025A" ]
                                      }
                                      """);

        Assert.AreEqual("The USB id '1532:025A' is listed more than once.", error.Message);
        Assert.AreEqual((3, 28), (error.Line, error.Position));
    }

    [TestMethod]
    [DataRow("""{ "format": 2, "name": 5 }""", "'name' has to be a string.")]
    [DataRow("""{ "format": 2, "name": null }""", "'name' has to be a string.")]
    [DataRow("""{ "format": 2, "image": " " }""", "'image' cannot be empty.")]
    [DataRow("""{ "format": 2, "models": "A" }""", "'models' has to be an array of model names.")]
    [DataRow("""{ "format": 2, "models": [ "" ] }""", "'models' cannot be empty.")]
    [DataRow("""{ "format": 2, "usbIds": "1532:0257" }""", "'usbIds' has to be an array of USB ids like \"1532:0257\".")]
    [DataRow("""{ "format": 2, "usbIds": [ 5 ] }""", "'usbIds' has to be a string.")]
    [DataRow("""{ "format": 2, "usbIds": [ "1532:257" ] }""", "'1532:257' in 'usbIds' is not a USB id. Use the vendor and product id with 4 hexadecimal digits each, like \"1532:0257\".")]
    [DataRow("""{ "format": 2, "usbIds": [ "0x1532:0257" ] }""", "'0x1532:0257' in 'usbIds' is not a USB id.")]
    [DataRow("""{ "format": 2, "type": "Keybaord" }""", "'Keybaord' is not a device type. Valid types are: Keyboard, Mouse, Headset, Mousepad, LedStripe, LedMatrix, Mainboard, GraphicsCard, DRAM, HeadsetStand, Keypad, Fan, Speaker, Cooler, Monitor, LedController, GameController, Chassis, Furniture, Wearable, Art, Unknown. Did you mean 'Keyboard'?")]
    [DataRow("""{ "format": 2, "type": "All" }""", "'All' is not a device type.")]
    [DataRow("""{ "format": 2, "type": [] }""", "'type' cannot be empty.")]
    [DataRow("""{ "format": 2, "type": 1 }""", "'type' has to be the name of a device type or an array of names.")]
    [DataRow("""{ "format": 2, "unit": 0 }""", "'unit' has to be a number in mm or an array [width, height] in mm, bigger than 0.")]
    [DataRow("""{ "format": 2, "unit": [ 19 ] }""", "'unit' has to be a number in mm or an array [width, height] in mm, bigger than 0.")]
    [DataRow("""{ "format": 2, "unit": "19mm" }""", "'unit' has to be a number in mm or an array [width, height] in mm, bigger than 0.")]
    [DataRow("""{ "format": 2, "w": "12mm" }""", "'12mm' is not a valid value for 'w'. Use a number in mm or a string in units like \"1.5u\".")]
    [DataRow("""{ "format": 2, "w": "1.5 u" }""", "'1.5 u' is not a valid value for 'w'.")]
    [DataRow("""{ "format": 2, "w": "1,5u" }""", "'1,5u' is not a valid value for 'w'.")]
    [DataRow("""{ "format": 2, "w": "u" }""", "'u' is not a valid value for 'w'.")]
    [DataRow("""{ "format": 2, "w": -1 }""", "'w' cannot be negative.")]
    [DataRow("""{ "format": 2, "h": "-1u" }""", "'h' cannot be negative.")]
    [DataRow("""{ "format": 2, "h": 1e40 }""", "'h' is too big.")]
    [DataRow("""{ "format": 2, "h": true }""", "'h' has to be a length. Use a number in mm or a string in units like \"1.5u\".")]
    [DataRow("""{ "format": 2, "shape": "Circel" }""", "'Circel' is not a shape. Use \"Rectangle\", \"Circle\" or an SVG path starting with 'M'. Did you mean 'Circle'?")]
    [DataRow("""{ "format": 2, "shape": "Custom" }""", "'Custom' is not a shape.")]
    [DataRow("""{ "format": 2, "images": { "": "a.png" } }""", "The names in 'images' cannot be empty.")]
    [DataRow("""{ "format": 2, "images": { "A": 1 } }""", "'images' has to be a string.")]
    [DataRow("""{ "format": 2, "leds": {} }""", "'leds' has to be an array.")]
    public void InvalidValueTest(string json, string expectedMessage)
    {
        Assert.StartsWith(expectedMessage, LoadError(json).Message);
    }

    [TestMethod]
    [DataRow("""5""", "A LED entry has to be an object.")]
    [DataRow("""{ "w": 5 }""", "A LED entry needs 'id' for a single LED or 'row', 'column', 'grid' or 'ring' for a group of LEDs.")]
    [DataRow("""{ "id": "Led1", "row": { "x": 0, "y": 0 } }""", "A LED entry can only have one of 'id', 'row', 'column', 'grid' and 'ring'.")]
    [DataRow("""{ "grid": { "x": 0, "y": 0, "columns": 1, "rows": 1 }, "ring": { "x": 0, "y": 0, "radius": 1 }, "leds": [ "Led1" ] }""", "A LED entry can only have one of 'id', 'row', 'column', 'grid' and 'ring'.")]
    [DataRow("""{ "id": "Led1", "y": 0 }""", "The LED 'Led1' has no 'x'.")]
    [DataRow("""{ "id": "Led1", "x": 0 }""", "The LED 'Led1' has no 'y'.")]
    [DataRow("""{ "id": "", "x": 0, "y": 0 }""", "'id' cannot be empty.")]
    [DataRow("""{ "id": "Led1", "x": 0, "y": 0, "gap": 1 }""", "'gap' is only allowed in a row or a column.")]
    [DataRow("""{ "id": "Led1", "x": 0, "y": 0, "leds": [ "Led2" ] }""", "'leds' is only allowed in a group, an entry with 'row', 'column', 'grid' or 'ring'.")]
    [DataRow("""{ "id": "Led1", "x": 0, "y": 0, "first": "Fan1" }""", "'first' is only allowed in a group, an entry with 'row', 'column', 'grid' or 'ring'.")]
    [DataRow("""{ "row": { "x": 0, "y": 0 }, "x": 0, "leds": [ "Led1" ] }""", "'x' is not allowed in a row. The position goes into 'row': { \"x\": …, \"y\": … }.")]
    [DataRow("""{ "column": { "x": 0, "y": 0 }, "image": "a.png", "leds": [ "Led1" ] }""", "'image' is not allowed in a column. Write the LED in 'leds' as an object with 'id' and 'image'.")]
    [DataRow("""{ "row": { "x": 0, "y": 0 } }""", "The row has no 'leds' or 'first'.")]
    [DataRow("""{ "row": { "x": 0, "y": 0 }, "leds": [ "Led1" ], "first": "Fan1", "count": 2 }""", "'leds' and 'first' cannot be used together. List the LEDs in 'leds' or number them with 'first' and 'count'.")]
    [DataRow("""{ "row": { "x": 0, "y": 0 }, "leds": [ "Led1" ], "count": 2 }""", "'count' is only allowed with 'first'.")]
    [DataRow("""{ "row": { "x": 0, "y": 0 }, "first": "Fan1" }""", "The row needs 'count' with 'first'.")]
    [DataRow("""{ "ring": { "x": 0, "y": 0, "radius": 1 }, "first": "Fan1" }""", "The ring needs 'count' with 'first'.")]
    [DataRow("""{ "row": { "x": 0, "y": 0 }, "first": "Fan1", "count": 0 }""", "'count' has to be a whole number bigger than 0.")]
    [DataRow("""{ "row": { "x": 0, "y": 0 }, "first": "Fan1", "count": 1.5 }""", "'count' has to be a whole number bigger than 0.")]
    [DataRow("""{ "row": { "x": 0, "y": 0 }, "first": "Keyboard_Escape", "count": 2 }""", "'first' needs a numbered LED id like \"LedStripe1\", 'Keyboard_Escape' has no number.")]
    [DataRow("""{ "row": { "x": 0, "y": 0 }, "first": "LedStrip1", "count": 2 }""", "'LedStrip1' is not a LED id. Did you mean 'LedStripe1'?")]
    [DataRow("""{ "row": { "x": 0, "y": 0 }, "first": "Fan120", "count": 10 }""", "10 LEDs from 'Fan120' go past the last LED of the family, 'Fan128'.")]
    [DataRow("""{ "row": { "x": 0, "y": 0 }, "first": "Keyboard_F20", "count": 6 }""", "6 LEDs from 'Keyboard_F20' go past the last LED of the family, 'Keyboard_F24'.")]
    [DataRow("""{ "row": { "x": 0, "y": 0 }, "first": "Fan1", "count": 2 }, { "id": "Fan2", "x": 0, "y": 0 }""", "The LED 'Fan2' is defined more than once.")]
    [DataRow("""{ "grid": { "x": 0, "y": 0, "columns": 2, "rows": 2 }, "leds": [ "Led1", "Led2", "Led3", "Led4", "Led5" ] }""", "The grid has 4 cells, but 5 LEDs in 'leds'.")]
    [DataRow("""{ "grid": { "x": 0, "y": 0, "columns": 2, "rows": 2 }, "first": "Fan1", "count": 5 }""", "The grid has 4 cells, but 'count' is 5.")]
    [DataRow("""{ "grid": { "x": 0, "y": 0, "columns": 10, "rows": 20 }, "first": "Fan1" }""", "The grid has 200 cells, but the LEDs from 'Fan1' end at 'Fan128'. Set 'count' if not every cell has a LED.")]
    [DataRow("""{ "grid": { "x": 0, "y": 0, "columns": 2, "rows": 2 } }""", "The grid has no 'leds' or 'first'.")]
    [DataRow("""{ "grid": { "x": 0, "y": 0, "columns": 2, "rows": 2 }, "first": "Fan1", "gap": 1 }""", "'gap' is only allowed in a row or a column. The distance between the LEDs of a grid is set by 'pitch' in 'grid'.")]
    [DataRow("""{ "ring": { "x": 0, "y": 0, "radius": 5 }, "leds": [ "Led1", { "id": "Led2", "gap": 1 } ] }""", "'gap' is only allowed in a row or a column. The LEDs of a ring are spread over 'span' in 'ring'.")]
    [DataRow("""{ "grid": [ 0, 0 ], "first": "Fan1" }""", "'grid' has to be an object with 'x', 'y', 'columns' and 'rows'.")]
    [DataRow("""{ "grid": { "x": 0, "y": 0, "columns": 2 }, "first": "Fan1" }""", "'grid' has no 'rows'.")]
    [DataRow("""{ "grid": { "x": 0, "y": 0, "columns": 0, "rows": 2 }, "first": "Fan1" }""", "'columns' has to be a whole number bigger than 0.")]
    [DataRow("""{ "grid": { "x": 0, "y": 0, "columns": 2, "rows": 2, "radius": 5 }, "first": "Fan1" }""", "Unknown property 'radius' in 'grid'.")]
    [DataRow("""{ "grid": { "x": 0, "y": 0, "columns": 2, "rows": 2, "pich": 5 }, "first": "Fan1" }""", "Unknown property 'pich' in 'grid'. Did you mean 'pitch'?")]
    [DataRow("""{ "grid": { "x": 0, "y": 0, "columns": 2, "rows": 2, "pitch": 0 }, "first": "Fan1" }""", "'pitch' has to be bigger than 0.")]
    [DataRow("""{ "grid": { "x": 0, "y": 0, "columns": 2, "rows": 2, "pitch": [ 5 ] }, "first": "Fan1" }""", "'pitch' has to be a length or an array [x, y] of lengths, bigger than 0.")]
    [DataRow("""{ "grid": { "x": 0, "y": 0, "columns": 2, "rows": 2, "order": "Snake" }, "first": "Fan1" }""", "'Snake' is not a valid value for 'order'. Valid values are: Rows, Columns, SnakeRows, SnakeColumns.")]
    [DataRow("""{ "grid": { "x": 0, "y": 0, "columns": 2, "rows": 2, "order": "rows" }, "first": "Fan1" }""", "'rows' is not a valid value for 'order'. Valid values are: Rows, Columns, SnakeRows, SnakeColumns. Did you mean 'Rows'?")]
    [DataRow("""{ "ring": { "x": 0, "y": 0 }, "first": "Fan1", "count": 2 }""", "'ring' has no 'radius'.")]
    [DataRow("""{ "ring": { "x": 0, "y": 0, "radius": "0u" }, "first": "Fan1", "count": 2 }""", "'radius' has to be bigger than 0.")]
    [DataRow("""{ "ring": { "x": 0, "y": 0, "radius": 5, "span": 0 }, "first": "Fan1", "count": 2 }""", "'span' has to be bigger than 0 and at most 360 degrees.")]
    [DataRow("""{ "ring": { "x": 0, "y": 0, "radius": 5, "span": 361 }, "first": "Fan1", "count": 2 }""", "'span' has to be bigger than 0 and at most 360 degrees.")]
    [DataRow("""{ "ring": { "x": 0, "y": 0, "radius": 5, "start": "90" }, "first": "Fan1", "count": 2 }""", "'start' has to be a number of degrees.")]
    [DataRow("""{ "ring": { "x": 0, "y": 0, "radius": 5, "direction": "CW" }, "first": "Fan1", "count": 2 }""", "'CW' is not a valid value for 'direction'. Valid values are: Clockwise, Counterclockwise.")]
    [DataRow("""{ "row": { "x": 0, "y": 0 }, "leds": [] }""", "'leds' of a group cannot be empty.")]
    [DataRow("""{ "row": { "x": 0 }, "leds": [ "Led1" ] }""", "'row' has no 'y'.")]
    [DataRow("""{ "row": [ 0, 0 ], "leds": [ "Led1" ] }""", "'row' has to be an object with 'x' and 'y'.")]
    [DataRow("""{ "row": { "x": 0, "y": 0 }, "leds": [ { "w": 5 } ] }""", "A LED in 'leds' has no 'id'.")]
    [DataRow("""{ "row": { "x": 0, "y": 0 }, "leds": [ 5 ] }""", "A LED in 'leds' has to be an id or an object with 'id'.")]
    [DataRow("""{ "row": { "x": 0, "y": 0 }, "leds": [ "Led1", "led1" ] }""", "The LED 'led1' is defined more than once.")]
    [DataRow("""{ "id": "Led1", "x": 0, "y": 0 }, { "row": { "x": 0, "y": 0 }, "leds": [ "Led1" ] }""", "The LED 'Led1' is defined more than once.")]
    public void InvalidEntryTest(string leds, string expectedMessage)
    {
        Assert.AreEqual(expectedMessage, LoadLedsError(leds).Message);
    }

    [TestMethod]
    public void DuplicateLedPositionTest()
    {
        LayoutError error = LoadError("""
                                      {
                                        "format": 2,
                                        "leds": [
                                          { "row": { "x": 0, "y": 0 }, "leds": [ "Led1", "Led2" ] },
                                          { "id": "Led2", "x": 0, "y": 20 }
                                        ]
                                      }
                                      """);

        Assert.AreEqual((5, 13), (error.Line, error.Position));
    }

    [TestMethod]
    [DataRow("""{ "row": { "x": 3e38, "y": 0 }, "leds": [ { "id": "Led1", "w": 3e38 }, "Led2" ] }""", "Led2")]
    [DataRow("""{ "column": { "x": 0, "y": 3e38 }, "h": 3e38, "leds": [ "Led1", "Led2" ] }""", "Led2")]
    [DataRow("""{ "grid": { "x": 3e38, "y": 0, "columns": 2, "rows": 1, "pitch": 3e38 }, "leds": [ "Led1", "Led2" ] }""", "Led2")]
    [DataRow("""{ "ring": { "x": 3e38, "y": 0, "radius": 3e38 }, "leds": [ "Led1", "Led2", "Led3", "Led4" ] }""", "Led2")]
    [DataRow("""{ "id": "Led1", "x": "300000000000000000000000000000000000000u", "y": 0 }""", "Led1")]
    [DataRow("""{ "id": "Led1", "x": 0, "y": 0, "h": "300000000000000000000000000000000000000u" }""", "Led1")]
    public void InfiniteLedTest(string led, string expectedId)
    {
        LayoutError error = LoadLedsError(led);

        // The error is at the id of the LED
        const string LAYOUT_START = """{ "format": 2, "unit": 20, "leds": [ """;
        Assert.AreEqual($"The position or size of the LED '{expectedId}' is too big.", error.Message);
        Assert.AreEqual((1, LAYOUT_START.Length + led.IndexOf($"\"{expectedId}\"", StringComparison.Ordinal) + 1), (error.Line, error.Position));
    }

    [TestMethod]
    [DataRow("w")]
    [DataRow("h")]
    public void InfiniteDeviceSizeTest(string name)
    {
        LayoutError error = LoadError($$"""{ "format": 2, "{{name}}": "300000000000000000000000000000000000000u" }""");

        Assert.AreEqual($"'{name}' is too big.", error.Message);
        Assert.AreEqual((1, 21), (error.Line, error.Position));
    }

    [TestMethod]
    [DataRow("""{ "Iso": { "remove": [ "Led1" ] } }""", "'Iso' is not a keyboard layout. Valid layouts are: ANSI, ISO, JIS, ABNT, KS. Did you mean 'ISO'?")]
    [DataRow("""{ "Unknown": { "remove": [ "Led1" ] } }""", "There is no variant for 'Unknown' keyboards, they use the LEDs of the layout.")]
    [DataRow("""{ "ISO": [] }""", "The variant 'ISO' has to be an object.")]
    [DataRow("""{ "ISO": { } }""", "The variant 'ISO' changes nothing. Add 'leds', 'remove' or 'image'.")]
    [DataRow("""{ "ISO": { "remove": "Led1" } }""", "'remove' has to be an array of LED ids.")]
    [DataRow("""{ "ISO": { "remove": [ "Led3" ] } }""", "The variant 'ISO' removes 'Led3', but the layout has no such LED. Did you mean 'Led1'?")]
    [DataRow("""{ "ISO": { "remove": [ "Led1", "LED1" ] } }""", "The variant 'ISO' removes 'LED1' more than once.")]
    [DataRow("""{ "ISO": { "remove": [ "Led1" ], "leds": [ { "id": "Led1", "x": 0, "y": 0 } ] } }""", "The variant 'ISO' removes 'Led1' and defines it again. Leave it out of 'remove' to replace it.")]
    [DataRow("""{ "ISO": { "leds": [ { "id": "Led3", "x": 0, "y": 0 }, { "id": "Led3", "x": 0, "y": 0 } ] } }""", "The LED 'Led3' is defined more than once in the variant 'ISO'.")]
    [DataRow("""[]""", "'variants' has to be an object with the keyboard layouts as names.")]
    public void InvalidVariantTest(string variants, string expectedMessage)
    {
        LayoutError error = LoadError($$"""{ "format": 2, "leds": [ { "row": { "x": 0, "y": 0 }, "leds": [ "Led1", "Led2" ] } ], "variants": {{variants}} }""");

        Assert.AreEqual(expectedMessage, error.Message);
    }

    #endregion
}
