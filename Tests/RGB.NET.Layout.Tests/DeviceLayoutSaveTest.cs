using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;

namespace RGB.NET.Layout.Tests;

[TestClass]
public class DeviceLayoutSaveTest
{
    #region Helper

    private static string LayoutPath(string name) => Path.Combine(AppContext.BaseDirectory, "Layouts", name);

    private static string SaveToString(DeviceLayout layout)
    {
        using MemoryStream stream = new();
        DeviceLayoutSerializer.Save(layout, stream);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static DeviceLayout Load(string json)
    {
        using MemoryStream stream = new(Encoding.UTF8.GetBytes(json));
        return DeviceLayoutSerializer.Load(stream);
    }

    private static DeviceLayout RoundTrip(DeviceLayout layout) => Load(SaveToString(layout));

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static int Count(string text, string value) => text.Split(value).Length - 1;

    private static DeviceLayout CreateCodeLayout() => new()
    {
        Name = "Test",
        Description = "Created in code",
        Author = "RGB.NET",
        Vendor = "RGB.NET",
        Model = "Test Device",
        Models = ["Test Device Wireless", "Test Device Mini"],
        UsbIds = [new UsbId(0x1532, 0x0257), new UsbId(0x046D, 0xC33C)],
        Type = RGBDeviceType.Keyboard | RGBDeviceType.LedStripe,
        Shape = Shape.Custom,
        ShapeData = "M 0,0 L 1,0 L 1,1 Z",
        Width = 100.25f,
        Height = 1f / 3f,
        Unit = new Size(10, 12.5f),
        Image = "Device.png",
        Images = ImmutableDictionary<string, string>.Empty.Add("White", "Device_White.png").Add("Ä \"quoted\"", "Images\\Ä.png"),
        CustomData = Json("""{ "Version": 2, "Tags": [ "a", null, true, 1.5e3 ] }"""),
        Leds =
        [
            new LedLayout { Id = "Keyboard_Custom1", X = 0.1f, Y = 0.2f, Width = 0.3f, Height = 1f / 7f },
            new LedLayout { Id = "Keyboard_Custom2", Shape = Shape.Circle, X = -5.5f, Y = 0, Width = 10, Height = 10, Image = "2.png" },
            new LedLayout { Id = "Keyboard_Custom3", Shape = Shape.Custom, ShapeData = "M 0,0 L 1,1 Z", X = 0.001f, Y = -100, Width = 3, Height = 3 },
            new LedLayout { Id = "Keyboard_Custom4", X = 1e7f, Y = 12345.678f, Width = 0, Height = 0, CustomData = Json("""{ "Note": "test" }""") }
        ],
        Variants = ImmutableDictionary<KeyboardLayoutType, LayoutVariant>.Empty
                                     .Add(KeyboardLayoutType.ISO, new LayoutVariant { Leds = [new LedLayout { Id = "Keyboard_Custom5", X = 1, Y = 2, Width = 3, Height = 4 }], RemovedLeds = ["Keyboard_Custom1"] })
                                     .Add(KeyboardLayoutType.JIS, new LayoutVariant { RemovedLeds = ["Keyboard_Custom2", "Keyboard_Custom3"] })
    };

    private static DeviceLayout CreateRandomLayout(float minPosition, float maxPosition)
    {
        Random random = new(42);
        ImmutableArray<LedLayout>.Builder leds = ImmutableArray.CreateBuilder<LedLayout>();
        for (int i = 0; i < 1000; i++)
            leds.Add(new LedLayout
            {
                Id = $"Led{i}",
                X = (float)(minPosition + (random.NextDouble() * (maxPosition - minPosition))),
                Y = (float)(minPosition + (random.NextDouble() * (maxPosition - minPosition))),
                Width = (float)(random.NextDouble() * 50),
                Height = (float)(random.NextDouble() * 50)
            });

        return new DeviceLayout { Leds = leds.ToImmutable() };
    }

    // Rows like code builds them, each LED placed after the one before it
    private static DeviceLayout CreateRandomRows(int seed)
    {
        Random random = new(seed);
        float unit = 15 + (float)(random.NextDouble() * 10);
        ImmutableArray<LedLayout>.Builder leds = ImmutableArray.CreateBuilder<LedLayout>();
        for (int row = 0; row < 20; row++)
        {
            float x = (float)(random.NextDouble() * 20) - 10;
            float y = (row * unit) + (float)random.NextDouble();
            float height = random.Next(3) == 0 ? unit * 2 : unit;
            for (int i = 0; i < 20; i++)
            {
                float width = random.Next(4) switch
                {
                    0 => unit,
                    1 => unit * 1.25f,
                    2 => (float)(random.NextDouble() * 30),
                    _ => unit * 2.75f
                };

                leds.Add(new LedLayout { Id = $"Led{row}_{i}", X = x, Y = y, Width = width, Height = height });

                x += width;
                if (random.Next(3) == 0)
                    x += random.Next(2) == 0 ? unit / 4 : (float)(random.NextDouble() * 10);
            }
        }

        return new DeviceLayout { Unit = new Size(unit, unit), Leds = leds.ToImmutable() };
    }

    #endregion

    #region Round-trip

    [TestMethod]
    public void RoundTripJsonFileTest()
    {
        DeviceLayout layout = DeviceLayoutSerializer.Load(LayoutPath("Keyboard.json"));

        LayoutAssert.AreEqual(layout, RoundTrip(layout));
    }

    [TestMethod]
    public void RoundTripXmlFileTest()
    {
        DeviceLayout layout = DeviceLayoutSerializer.Load(LayoutPath("Keyboard.xml"));
        DeviceLayout loaded = RoundTrip(layout);

        // The custom data is converted to JSON
        LayoutAssert.AreEqual(layout, loaded, false);
        Assert.IsInstanceOfType<JsonElement>(loaded.CustomData);
    }

    [TestMethod]
    public void RoundTripCodeLayoutTest()
    {
        DeviceLayout layout = CreateCodeLayout();
        DeviceLayout loaded = RoundTrip(layout);

        LayoutAssert.AreEqual(layout, loaded);

        // A loaded layout is saved the same way again
        Assert.AreEqual(SaveToString(layout), SaveToString(loaded));
    }

    [TestMethod]
    public void RoundTripEmptyLayoutTest()
    {
        DeviceLayout layout = new();

        LayoutAssert.AreEqual(layout, RoundTrip(layout));
    }

    [TestMethod]
    public void RoundTripRandomPositionsTest()
    {
        DeviceLayout layout = CreateRandomLayout(-1000, 1000);

        LayoutAssert.AreEqual(layout, RoundTrip(layout));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void RoundTripRandomRowsTest(int seed)
    {
        DeviceLayout layout = CreateRandomRows(seed);
        string json = SaveToString(layout);

        LayoutAssert.AreEqual(layout, Load(json));

        // Every line of LEDs is found as a row
        Assert.AreEqual(20, Count(json, "\"row\":"));
        Assert.AreEqual(0, Count(json, "\"x\": ") - 20);
    }

    [TestMethod]
    public void RoundTripVariantsTest()
    {
        DeviceLayout layout = DeviceLayoutSerializer.Load(LayoutPath("Keyboard.json"));
        DeviceLayout loaded = RoundTrip(layout);

        foreach (KeyboardLayoutType type in Enum.GetValues<KeyboardLayoutType>())
            LayoutAssert.AreEqual(layout.GetVariant(type), loaded.GetVariant(type));
    }

    #endregion

    #region Format

    [TestMethod]
    public void FormatTest()
    {
        // Written by the writer, so it stays the same
        const string JSON = """
                            {
                              "$schema": "https://raw.githubusercontent.com/DarthAffe/RGB.NET/master/RGB.NET.Layout/DeviceLayout.v2.schema.json",
                              "format": 2,
                              "name": "Test",
                              "usbIds": [ "1532:0257", "1532:0258" ],
                              "type": [ "Keyboard", "Mousepad" ],
                              "w": 150,
                              "h": 60,
                              "image": "Device.png",
                              "leds": [
                                { "row": { "x": "0.25u", "y": 5 }, "gap": "0.5u", "leds": [ "Keyboard_Escape", "Keyboard_F1", "Keyboard_F2" ] },
                                {
                                  "row": { "x": "0.25u", "y": "1.5u" },
                                  "leds": [
                                    "Keyboard_GraveAccentAndTilde", "Keyboard_1", "Keyboard_2", "Keyboard_3", "Keyboard_4", "Keyboard_5",
                                    "Keyboard_6", { "id": "Keyboard_Backspace", "w": "2u", "image": "Backspace.png" },
                                    { "id": "Keyboard_Insert", "gap": 2.5 }
                                  ]
                                },
                                {
                                  "column": { "x": 140, "y": 5 },
                                  "w": 8,
                                  "h": 8,
                                  "gap": 2,
                                  "shape": "Circle",
                                  "leds": [ "Fan1", "Fan2", "Fan3", "Fan4" ]
                                },
                                { "id": "Logo", "x": 50.5, "y": 50, "w": 8, "h": 4, "data": { "Glow": true, "Colors": [ 1, 2 ] } }
                              ],
                              "variants": {
                                "ISO": {
                                  "leds": [
                                    { "id": "Keyboard_NonUsBackslash", "x": "1.25u", "y": "2.5u" }
                                  ],
                                  "remove": [ "Keyboard_Insert" ]
                                }
                              }
                            }

                            """;

        Assert.AreEqual(JSON.ReplaceLineEndings("\n"), SaveToString(Load(JSON)));
    }

    [TestMethod]
    public void RowsFromSingleLedsTest()
    {
        DeviceLayout layout = Load("""
                                   {
                                     "format": 2,
                                     "unit": 16,
                                     "leds": [
                                       { "id": "Led1", "x": 0, "y": 0 },
                                       { "id": "Led2", "x": 16, "y": 0 },
                                       { "id": "Led3", "x": 36, "y": 0, "w": 32 },
                                       { "id": "Led4", "x": 0, "y": 16 },
                                       { "id": "Led5", "x": 0, "y": 32 },
                                       { "id": "Led6", "x": 0, "y": 48 },
                                       { "id": "Led7", "x": 100, "y": 100 }
                                     ]
                                   }
                                   """);

        string json = SaveToString(layout);

        // Led4 to Led6 are a column, Led7 stays alone
        StringAssert.Contains(json, """{ "row": { "x": 0, "y": 0 }, "leds": [ "Led1", "Led2", { "id": "Led3", "gap": 4, "w": "2u" } ] }""");
        StringAssert.Contains(json, """{ "column": { "x": 0, "y": "1u" }, "leds": [ "Led4", "Led5", "Led6" ] }""");
        StringAssert.Contains(json, """{ "id": "Led7", "x": 100, "y": 100 }""");
        LayoutAssert.AreEqual(layout, Load(json));
    }

    [TestMethod]
    public void OverlappingLedsAreNotARowTest()
    {
        DeviceLayout layout = new() { Leds = [new LedLayout { Id = "Led1", Width = 10, Height = 10 }, new LedLayout { Id = "Led2", X = 5, Width = 10, Height = 10 }] };

        string json = SaveToString(layout);

        Assert.AreEqual(2, Count(json, "{ \"id\":"));
        LayoutAssert.AreEqual(layout, Load(json));
    }

    [TestMethod]
    public void LinesFitTest()
    {
        string json = SaveToString(DeviceLayoutSerializer.Load(LayoutPath("Keyboard.json")));

        foreach (string line in json.Split('\n'))
            Assert.IsLessThanOrEqualTo(120, line.Length, line);
    }

    [TestMethod]
    public void XmlCustomDataTest()
    {
        XElement data = XElement.Parse("""
                                       <CustomData Version="2" xmlns:x="urn:test">
                                         <DeviceImage>Device.png</DeviceImage>
                                         <LogicalLayouts>
                                           <LogicalLayout Name="DE" Image="DE.png" />
                                           <LogicalLayout Name="US" Image="US.png" />
                                         </LogicalLayouts>
                                         <Empty />
                                         <Mixed Name="a">text</Mixed>
                                       </CustomData>
                                       """);

        DeviceLayout loaded = RoundTrip(new DeviceLayout { CustomData = data, Leds = [new LedLayout { Id = "Led1", CustomData = new XElement("CustomData", "only text") }] });

        LayoutAssert.AreEqual(Json("""
                                   {
                                     "Version": "2",
                                     "DeviceImage": "Device.png",
                                     "LogicalLayouts": { "LogicalLayout": [ { "Name": "DE", "Image": "DE.png" }, { "Name": "US", "Image": "US.png" } ] },
                                     "Empty": "",
                                     "Mixed": { "Name": "a", "#text": "text" }
                                   }
                                   """), loaded.CustomData);
        LayoutAssert.AreEqual(Json("\"only text\""), loaded.Leds[0].CustomData);
    }

    [TestMethod]
    public void UnsupportedCustomDataTest()
    {
        Assert.ThrowsExactly<NotSupportedException>(() => SaveToString(new DeviceLayout { CustomData = 42 }));
        Assert.ThrowsExactly<NotSupportedException>(() => SaveToString(new DeviceLayout { Leds = [new LedLayout { Id = "Led1", CustomData = "text" }] }));
    }

    [TestMethod]
    public void CustomShapeWithoutDataTest()
    {
        DeviceLayout loaded = RoundTrip(new DeviceLayout { Shape = Shape.Custom, Leds = [new LedLayout { Id = "Led1", Shape = Shape.Custom }] });

        Assert.AreEqual(Shape.Rectangle, loaded.Shape);
        Assert.AreEqual(Shape.Rectangle, loaded.Leds[0].Shape);
    }

    [TestMethod]
    public void RoundTripVariantImagesTest()
    {
        DeviceLayout layout = new()
        {
            Image = "K1-ANSI.png",
            Leds = [new LedLayout { Id = "Led1" }],
            Variants = ImmutableDictionary<KeyboardLayoutType, LayoutVariant>.Empty
                                         .Add(KeyboardLayoutType.ISO, new LayoutVariant { Image = "K1-ISO.png" })
                                         .Add(KeyboardLayoutType.JIS, new LayoutVariant { Images = ImmutableDictionary<string, string>.Empty.Add("White", "K1-JIS-White.png") })
                                         .Add(KeyboardLayoutType.KS, new LayoutVariant { Image = "K1-ANSI.png" })
        };

        string json = SaveToString(layout);
        DeviceLayout loaded = Load(json);

        // The image of the layout changes nothing
        CollectionAssert.AreEquivalent(new[] { KeyboardLayoutType.ISO, KeyboardLayoutType.JIS }, loaded.Variants.Keys.ToArray());
        Assert.AreEqual("K1-ISO.png", loaded.GetVariant(KeyboardLayoutType.ISO).Image);
        Assert.IsNull(loaded.GetVariant(KeyboardLayoutType.JIS).Image);
        Assert.AreEqual("K1-JIS-White.png", loaded.GetVariant(KeyboardLayoutType.JIS).Images["White"]);
        Assert.AreEqual("K1-ANSI.png", loaded.GetVariant(KeyboardLayoutType.KS).Image);
        Assert.AreEqual(1, Count(json, "K1-ANSI.png"));
    }

    [TestMethod]
    public void VariantChangesNothingTest()
    {
        DeviceLayout layout = new()
        {
            Leds = [new LedLayout { Id = "Led1" }, new LedLayout { Id = "Led2" }],
            Variants = ImmutableDictionary<KeyboardLayoutType, LayoutVariant>.Empty
                                         .Add(KeyboardLayoutType.ISO, new LayoutVariant { RemovedLeds = ["Led3"] })
                                         .Add(KeyboardLayoutType.JIS, new LayoutVariant { Leds = [new LedLayout { Id = "Led1", X = 5 }], RemovedLeds = ["Led1", "Led2", "led2", "Led9"] })
                                         .Add(KeyboardLayoutType.KS, new LayoutVariant())
        };

        DeviceLayout loaded = RoundTrip(layout);

        // Removing what is not there or what is defined again changes nothing
        Assert.HasCount(1, loaded.Variants);
        CollectionAssert.AreEqual(new[] { "Led2" }, loaded.Variants[KeyboardLayoutType.JIS].RemovedLeds.ToArray());
        foreach (KeyboardLayoutType type in Enum.GetValues<KeyboardLayoutType>())
            LayoutAssert.AreEqual(layout.GetVariant(type).Leds, loaded.GetVariant(type).Leds);
    }

    [TestMethod]
    [DataRow(0, "'' is not a valid LED id.")]
    [DataRow(1, "' Led1' is not a valid LED id.")]
    [DataRow(2, "The LED 'led1' is in the layout more than once.")]
    [DataRow(3, "The LED 'Led1' has a position that is not a finite number.")]
    [DataRow(4, "The width of the LED 'Led1' has to be a finite number and cannot be negative.")]
    [DataRow(5, "The height of the layout has to be a finite number and cannot be negative.")]
    [DataRow(6, "The width of the unit has to be a finite number bigger than 0.")]
    [DataRow(7, "The shape of the LED 'Led1' has to be an SVG path starting with 'M'.")]
    [DataRow(8, "The image of the layout cannot be empty.")]
    [DataRow(9, "The names and paths of the images of the LED 'Led1' cannot be empty.")]
    [DataRow(10, "The model names cannot be empty.")]
    [DataRow(11, "There cannot be a variant for 'Unknown' keyboards.")]
    [DataRow(12, "The LED 'Led2' is in the variant 'ISO' more than once.")]
    [DataRow(13, "The USB ids cannot be listed more than once.")]
    [DataRow(14, "The image of the variant 'ISO' cannot be empty.")]
    public void InvalidLayoutTest(int index, string expectedMessage)
    {
        LedLayout led = new() { Id = "Led1", Width = 1, Height = 1 };
        ImmutableDictionary<KeyboardLayoutType, LayoutVariant> noVariants = ImmutableDictionary<KeyboardLayoutType, LayoutVariant>.Empty;
        DeviceLayout layout = index switch
        {
            0 => new DeviceLayout { Leds = [new LedLayout { Id = "" }] },
            1 => new DeviceLayout { Leds = [new LedLayout { Id = " Led1" }] },
            2 => new DeviceLayout { Leds = [led, new LedLayout { Id = "led1" }] },
            3 => new DeviceLayout { Leds = [new LedLayout { Id = "Led1", X = float.NaN }] },
            4 => new DeviceLayout { Leds = [new LedLayout { Id = "Led1", Width = -1 }] },
            5 => new DeviceLayout { Height = float.PositiveInfinity },
            6 => new DeviceLayout { Unit = new Size(0, 1) },
            7 => new DeviceLayout { Leds = [new LedLayout { Id = "Led1", Shape = Shape.Custom, ShapeData = "L 1,1" }] },
            8 => new DeviceLayout { Image = " " },
            9 => new DeviceLayout { Leds = [new LedLayout { Id = "Led1", Images = ImmutableDictionary<string, string>.Empty.Add("DE", "") }] },
            10 => new DeviceLayout { Models = [""] },
            11 => new DeviceLayout { Variants = noVariants.Add(KeyboardLayoutType.Unknown, new LayoutVariant { RemovedLeds = ["Led1"] }) },
            13 => new DeviceLayout { UsbIds = [new UsbId(1, 2), new UsbId(1, 2)] },
            14 => new DeviceLayout { Variants = noVariants.Add(KeyboardLayoutType.ISO, new LayoutVariant { Image = "" }) },
            _ => new DeviceLayout { Variants = noVariants.Add(KeyboardLayoutType.ISO, new LayoutVariant { Leds = [new LedLayout { Id = "Led2" }, new LedLayout { Id = "Led2" }] }) }
        };

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => SaveToString(layout));
        Assert.StartsWith(expectedMessage, exception.Message);
    }

    #endregion

    #region Files and Streams

    [TestMethod]
    public void SaveFileTest()
    {
        string path = Path.Combine(Path.GetTempPath(), $"RGB.NET.Layout.Tests.{Guid.NewGuid():N}.json");
        try
        {
            // An existing longer file is replaced completely
            File.WriteAllText(path, new string('x', 100_000));

            DeviceLayout layout = DeviceLayoutSerializer.Load(LayoutPath("Keyboard.json"));
            DeviceLayoutSerializer.Save(layout, path);

            DeviceLayout loaded = DeviceLayoutSerializer.Load(path);
            LayoutAssert.AreEqual(layout, loaded);
            Assert.AreEqual(path, loaded.Source);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public void SaveFileKeepsFileOnErrorTest()
    {
        string path = Path.Combine(Path.GetTempPath(), $"RGB.NET.Layout.Tests.{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, "old");

            Assert.ThrowsExactly<ArgumentException>(() => DeviceLayoutSerializer.Save(new DeviceLayout { Width = -1 }, path));
            Assert.AreEqual("old", File.ReadAllText(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public void SaveLeavesStreamOpenTest()
    {
        using MemoryStream stream = new();
        DeviceLayoutSerializer.Save(new DeviceLayout(), stream);

        Assert.IsTrue(stream.CanWrite);
        Assert.IsGreaterThan(0, stream.Length);
    }

    [TestMethod]
    public void SaveWithoutBomTest()
    {
        using MemoryStream stream = new();
        DeviceLayoutSerializer.Save(new DeviceLayout(), stream);

        Assert.AreEqual((byte)'{', stream.ToArray()[0]);
    }

    [TestMethod]
    public void SavedFileMatchesTheSchemaTest()
    {
        HashSet<string> layouts = ["Keyboard.json", "Keyboard.xml"];
        foreach (string file in layouts)
            Assert.IsTrue(LayoutSchemaTest.MatchesSchema(SaveToString(DeviceLayoutSerializer.Load(LayoutPath(file)))), file);

        Assert.IsTrue(LayoutSchemaTest.MatchesSchema(SaveToString(CreateCodeLayout())));
    }

    [TestMethod]
    public void SaveArgumentsTest()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => DeviceLayoutSerializer.Save(null, new MemoryStream()));
        Assert.ThrowsExactly<ArgumentNullException>(() => DeviceLayoutSerializer.Save(new DeviceLayout(), (Stream)null));
        Assert.ThrowsExactly<ArgumentNullException>(() => DeviceLayoutSerializer.Save(new DeviceLayout(), (string)null));
    }

    #endregion
}
