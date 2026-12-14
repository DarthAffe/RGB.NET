using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using Json.Schema;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;

namespace RGB.NET.Layout.Tests;

[TestClass]
public class LayoutSchemaTest
{
    #region Properties & Fields

    private static readonly JsonDocumentOptions JSONC = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    private static readonly string SCHEMA_TEXT = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "DeviceLayout.v2.schema.json"));
    private static readonly JsonElement SCHEMA_JSON = JsonDocument.Parse(SCHEMA_TEXT).RootElement;
    private static readonly JsonSchema SCHEMA = JsonSchema.FromText(SCHEMA_TEXT);
    private static readonly JsonSchema LED_ID_SCHEMA = JsonSchema.FromText(Definition("ledId").GetRawText());

    #endregion

    #region Helper

    private static JsonElement Definition(string name) => SCHEMA_JSON.GetProperty("$defs").GetProperty(name);

    private static bool IsValid(JsonSchema schema, string json) => schema.Evaluate(JsonDocument.Parse(json, JSONC).RootElement).IsValid;

    private static bool IsValidLedId(string id) => IsValid(LED_ID_SCHEMA, JsonSerializer.Serialize(id));

    internal static bool MatchesSchema(string json) => IsValid(SCHEMA, json);

    #endregion

    #region Tests

    [TestMethod]
    public void FilesMatchTheSchemaTest()
    {
        string[] files = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Layouts"), "*.json")
                                  .Where(x => Path.GetFileName(x) != "Invalid.json")
                                  .ToArray();
        Assert.IsNotEmpty(files);

        foreach (string file in files)
        {
            // Everything the schema accepts has to load as well
            DeviceLayoutSerializer.Load(file);
            Assert.IsTrue(IsValid(SCHEMA, File.ReadAllText(file)), file);
        }
    }

    [TestMethod]
    [DataRow("""{ "format": 2 }""")]
    [DataRow("""{ "format": 2, "type": [ "Keyboard", "Mouse" ], "unit": [ 20, 18 ], "w": "5u", "h": 10.5, "shape": "M 0,0 L 1,1 Z", "data": { "x": [] } }""")]
    [DataRow("""{ "format": 2, "leds": [ { "id": "Keyboard_A", "x": -1, "y": "-0.5u", "w": ".5u", "shape": "Circle", "images": { "DE": "a.png" }, "data": 1 } ] }""")]
    [DataRow("""{ "format": 2, "leds": [ { "row": { "x": 0, "y": 0 }, "leds": [ "Keyboard_A", { "id": "Keyboard_B", "gap": "-0.25u", "w": "2u" } ], "gap": 1, "h": 5 } ] }""")]
    [DataRow("""{ "format": 2, "leds": [ { "column": { "x": 0, "y": 0 }, "leds": [ "LedStripe1", "LedStripe2048" ], "shape": "Circle" } ] }""")]
    [DataRow("""{ "format": 2, "leds": [ { "id": "Keyboard_A", "x": 0, "y": 0 } ], "variants": { "ISO": { "remove": [ "Keyboard_A" ] }, "KS": { "leds": [ { "id": "Keyboard_A", "x": 0, "y": 0 } ] } } }""")]
    [DataRow("""{ "format": 2, "leds": [ { "row": { "x": 0, "y": 0 }, "first": "LedStripe1", "count": 60, "w": 5, "gap": 11.67 } ] }""")]
    [DataRow("""{ "format": 2, "leds": [ { "column": { "x": 0, "y": 0 }, "first": "Keyboard_F1", "count": 12 } ] }""")]
    [DataRow("""{ "format": 2, "leds": [ { "grid": { "x": 0, "y": 0, "columns": 8, "rows": 8, "pitch": 10, "order": "SnakeRows" }, "first": "LedMatrix1", "w": 8, "h": 8 } ] }""")]
    [DataRow("""{ "format": 2, "leds": [ { "grid": { "x": 0, "y": 0, "columns": 4, "rows": 4, "pitch": [ "1u", 12 ] }, "first": "LedMatrix1", "count": 10 } ] }""")]
    [DataRow("""{ "format": 2, "leds": [ { "grid": { "x": 0, "y": 0, "columns": 2, "rows": 1, "order": "Columns" }, "leds": [ "Keyboard_A", { "id": "Keyboard_B", "shape": "Circle" } ] } ] }""")]
    [DataRow("""{ "format": 2, "leds": [ { "ring": { "x": 60, "y": 60, "radius": 50 }, "first": "Fan1", "count": 12, "w": 6, "h": 6, "shape": "Circle" } ] }""")]
    [DataRow("""{ "format": 2, "leds": [ { "ring": { "x": 0, "y": 0, "radius": "2.5u", "start": -90, "span": 180, "direction": "Counterclockwise" }, "leds": [ "Fan1", { "id": "Fan2", "w": 3 } ] } ] }""")]
    public void ValidLayoutTest(string json)
    {
        DeviceLayoutSerializer.Load(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json)));
        Assert.IsTrue(IsValid(SCHEMA, json));
    }

    [TestMethod]
    [DataRow("""{ }""")]
    [DataRow("""{ "format": 3 }""")]
    [DataRow("""{ "format": 2, "nmae": "Test" }""")]
    [DataRow("""{ "format": 2, "type": "Keybaord" }""")]
    [DataRow("""{ "format": 2, "type": [] }""")]
    [DataRow("""{ "format": 2, "unit": 0 }""")]
    [DataRow("""{ "format": 2, "unit": [ 19 ] }""")]
    [DataRow("""{ "format": 2, "w": "12mm" }""")]
    [DataRow("""{ "format": 2, "w": "-1u" }""")]
    [DataRow("""{ "format": 2, "shape": "Circel" }""")]
    [DataRow("""{ "format": 2, "image": "" }""")]
    [DataRow("""{ "format": 2, "leds": [ { "w": 5 } ] }""")]
    [DataRow("""{ "format": 2, "leds": [ { "id": "Keyboard_A", "x": 0 } ] }""")]
    [DataRow("""{ "format": 2, "leds": [ { "id": "Keyboard_A", "x": 0, "y": 0, "gap": 1 } ] }""")]
    [DataRow("""{ "format": 2, "leds": [ { "id": "Keyboard_A", "row": { "x": 0, "y": 0 }, "leds": [ "Keyboard_B" ] } ] }""")]
    [DataRow("""{ "format": 2, "leds": [ { "row": { "x": 0, "y": 0 }, "x": 0, "leds": [ "Keyboard_A" ] } ] }""")]
    [DataRow("""{ "format": 2, "leds": [ { "row": { "x": 0, "y": 0 }, "leds": [] } ] }""")]
    [DataRow("""{ "format": 2, "leds": [ { "row": { "x": 0 }, "leds": [ "Keyboard_A" ] } ] }""")]
    [DataRow("""{ "format": 2, "leds": [ { "row": { "x": 0, "y": 0 }, "leds": [ { "w": 5 } ] } ] }""")]
    [DataRow("""{ "format": 2, "variants": { "Iso": { "remove": [ "Keyboard_A" ] } } }""")]
    [DataRow("""{ "format": 2, "variants": { "Unknown": { "remove": [ "Keyboard_A" ] } } }""")]
    [DataRow("""{ "format": 2, "leds": [ { "id": "Keyboard_A", "x": 0, "y": 0 } ], "variants": { "ISO": { } } }""")]
    [DataRow("""{ "format": 2, "leds": [ { "row": { "x": 0, "y": 0 }, "leds": [ "Fan1" ], "first": "Fan2", "count": 2 } ] }""")]
    [DataRow("""{ "format": 2, "leds": [ { "row": { "x": 0, "y": 0 }, "first": "Fan1" } ] }""")]
    [DataRow("""{ "format": 2, "leds": [ { "row": { "x": 0, "y": 0 }, "leds": [ "Fan1" ], "count": 2 } ] }""")]
    [DataRow("""{ "format": 2, "leds": [ { "row": { "x": 0, "y": 0 }, "first": "Keyboard_Escape", "count": 2 } ] }""")]
    [DataRow("""{ "format": 2, "leds": [ { "row": { "x": 0, "y": 0 }, "first": "Fan1", "count": 0 } ] }""")]
    [DataRow("""{ "format": 2, "leds": [ { "grid": { "x": 0, "y": 0, "columns": 2 }, "first": "Fan1" } ] }""")]
    [DataRow("""{ "format": 2, "leds": [ { "grid": { "x": 0, "y": 0, "columns": 2, "rows": 2 }, "first": "Fan1", "gap": 1 } ] }""")]
    [DataRow("""{ "format": 2, "leds": [ { "grid": { "x": 0, "y": 0, "columns": 2, "rows": 2, "pitch": "0u" }, "first": "Fan1" } ] }""")]
    [DataRow("""{ "format": 2, "leds": [ { "grid": { "x": 0, "y": 0, "columns": 2, "rows": 2, "order": "Snake" }, "first": "Fan1" } ] }""")]
    [DataRow("""{ "format": 2, "leds": [ { "ring": { "x": 0, "y": 0, "radius": 5 }, "leds": [ { "id": "Fan1", "gap": 1 } ] } ] }""")]
    [DataRow("""{ "format": 2, "leds": [ { "ring": { "x": 0, "y": 0, "radius": 5, "span": 0 }, "first": "Fan1", "count": 2 } ] }""")]
    [DataRow("""{ "format": 2, "leds": [ { "ring": { "x": 0, "y": 0, "radius": 0 }, "first": "Fan1", "count": 2 } ] }""")]
    [DataRow("""{ "format": 2, "leds": [ { "ring": { "x": 0, "y": 0, "radius": 5, "direction": "CW" }, "first": "Fan1", "count": 2 } ] }""")]
    public void InvalidLayoutTest(string json)
    {
        Assert.IsFalse(IsValid(SCHEMA, json));
        Assert.ThrowsExactly<LayoutException>(() => DeviceLayoutSerializer.Load(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json))));
    }

    [TestMethod]
    public void LedIdsTest()
    {
        // The schema has to know every id of this version
        foreach (string name in Enum.GetNames<LedId>().Where(x => x != nameof(LedId.Invalid)))
            Assert.IsTrue(IsValidLedId(name), name);

        foreach (JsonElement name in Definition("ledId").GetProperty("anyOf")[0].GetProperty("enum").EnumerateArray())
            Assert.IsTrue(Enum.TryParse(name.GetString(), false, out LedId _), name.GetString());

        string[] invalid = ["Invalid", "Keyboard_Escap", "keyboard_escape", "Mouse0", "Mouse01", "Mouse129", "LedStripe2049", "Custom1025", "Keyboard_Custom", ""];
        foreach (string name in invalid)
            Assert.IsFalse(IsValidLedId(name), name);
    }

    [TestMethod]
    public void DeviceTypesTest()
    {
        string[] expected = Enum.GetValues<RGBDeviceType>().Where(x => BitOperations.PopCount((uint)x) == 1).Select(x => x.ToString()).ToArray();
        string[] actual = Definition("deviceType").GetProperty("enum").EnumerateArray().Select(x => x.GetString()!).ToArray();

        CollectionAssert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void KeyboardLayoutsTest()
    {
        string[] expected = Enum.GetNames<KeyboardLayoutType>().Where(x => x != nameof(KeyboardLayoutType.Unknown)).ToArray();
        string[] actual = SCHEMA_JSON.GetProperty("properties").GetProperty("variants").GetProperty("propertyNames").GetProperty("enum")
                                     .EnumerateArray().Select(x => x.GetString()!).ToArray();

        CollectionAssert.AreEqual(expected, actual);
    }

    #endregion
}
