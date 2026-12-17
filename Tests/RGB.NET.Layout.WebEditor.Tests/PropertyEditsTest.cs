using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Tests;

[TestClass]
public class PropertyEditsTest
{
    #region Constants

    private const float UNIT = 19.05f;

    private const string JSON = """
                                { "format": 2, "type": "Keyboard", "leds": [
                                  { "id": "Keyboard_A", "x": 0, "y": 0 },
                                  { "id": "Keyboard_B", "x": 20, "y": 0 }
                                ] }
                                """;

    #endregion

    #region Helper

    private static LayoutDocument Open(params string[] selected)
    {
        LayoutDocument document = new("Test", LayoutOrigin.Json, JSON, null, null, [], new ImageLibrary());
        document.Select(selected);
        return document;
    }

    private static LedLayout Led(LayoutDocument document, string id) => document.Layout!.Leds.Single(x => x.Id == id);

    #endregion

    #region Tests

    [TestMethod]
    public void CommonTest()
    {
        Assert.AreEqual("1u", PropertyEdits.GetCommon(["1u", "1u"]));
        Assert.IsNull(PropertyEdits.GetCommon(["1u", "2u"]));
        Assert.IsNull(PropertyEdits.GetCommon([]));
        Assert.IsNull(PropertyEdits.GetCommon([null, null]));
    }

    [TestMethod]
    public void LengthTest()
    {
        LayoutDocument document = Open("Keyboard_A", "Keyboard_B");

        Assert.IsNull(PropertyEdits.SetLength(document, LedLength.Y, "0.5u"));
        Assert.IsTrue(document.Layout!.Leds.All(x => x.Y == Snapping.Units(0.5, UNIT)));
        Assert.AreEqual("0.5u", PropertyEdits.Format(Led(document, "Keyboard_A"), LedLength.Y, document.Layout.Unit));

        Assert.IsNull(PropertyEdits.SetLength(document, LedLength.Width, "12.5"));
        Assert.AreEqual(12.5f, Led(document, "Keyboard_B").Width);

        Assert.AreEqual("'x' has to be a length in mm, like 12.5, or in units, like 1.5u.", PropertyEdits.SetLength(document, LedLength.X, "a"));
        Assert.AreEqual("The height cannot be negative.", PropertyEdits.SetLength(document, LedLength.Height, "-1"));
    }

    [TestMethod]
    public void ShapeTest()
    {
        LayoutDocument document = Open("Keyboard_A");

        // A path starts as the full box
        Assert.IsNull(PropertyEdits.SetShape(document, Shape.Custom));
        Assert.AreEqual("M0,0 L1,0 L1,1 L0,1 Z", Led(document, "Keyboard_A").ShapeData);

        Assert.IsNull(PropertyEdits.SetPath(document, " M0,0 L1,0 L0,1 Z "));
        Assert.AreEqual("M0,0 L1,0 L0,1 Z", Led(document, "Keyboard_A").ShapeData);
        Assert.IsNotNull(PropertyEdits.SetPath(document, "X"));

        Assert.IsNull(PropertyEdits.SetShape(document, Shape.Circle));
        Assert.AreEqual(Shape.Circle, Led(document, "Keyboard_A").Shape);
        Assert.IsNull(Led(document, "Keyboard_A").ShapeData);
    }

    [TestMethod]
    public void ImageTest()
    {
        LayoutDocument document = Open("Keyboard_A");

        Assert.IsNull(PropertyEdits.SetImage(document, null, " Keys/A.png "));
        Assert.IsNull(PropertyEdits.SetImage(document, "DE", "Keys/A-DE.png"));
        Assert.AreEqual("Keys/A.png", Led(document, "Keyboard_A").Image);
        Assert.AreEqual("Keys/A-DE.png", Led(document, "Keyboard_A").Images["DE"]);

        Assert.IsNull(PropertyEdits.SetImage(document, "DE", ""));
        Assert.IsNull(PropertyEdits.SetImage(document, null, " "));
        Assert.IsNull(Led(document, "Keyboard_A").Image);
        Assert.IsEmpty(Led(document, "Keyboard_A").Images);

        Assert.IsNull(PropertyEdits.SetDeviceImage(document, null, "Device.png"));
        Assert.AreEqual("Device.png", document.Layout!.Image);
    }

    [TestMethod]
    public void VariantImageTest()
    {
        LayoutDocument document = new("Test", LayoutOrigin.Json, """
                                                                 { "format": 2, "type": "Keyboard", "image": "K1.png",
                                                                   "leds": [ { "id": "Keyboard_A", "x": 0, "y": 0 } ],
                                                                   "variants": { "ISO": { "leds": [ { "id": "Keyboard_B", "x": 20, "y": 0 } ] } } }
                                                                 """, null, null, [], new ImageLibrary());

        // Only for a shown variant
        Assert.IsNotNull(PropertyEdits.SetVariantImage(document, null, "K1-ISO.png"));

        document.Variant = KeyboardLayoutType.ISO;
        Assert.IsNull(PropertyEdits.SetVariantImage(document, null, "K1-ISO.png"));
        Assert.AreEqual("K1-ISO.png", document.View!.Image);
        Assert.AreEqual("K1.png", document.Layout!.Image);

        // Changing the LEDs of the variant keeps its image
        document.Select(["Keyboard_B"]);
        Assert.IsNull(document.Move(Snapping.Units(1, UNIT), 0));
        Assert.AreEqual("K1-ISO.png", document.Layout!.Variants[KeyboardLayoutType.ISO].Image);

        Assert.IsNull(PropertyEdits.SetVariantImage(document, "White", "K1-ISO-White.png"));
        Assert.AreEqual("K1-ISO-White.png", document.View!.Images["White"]);

        Assert.IsNull(PropertyEdits.SetVariantImage(document, null, " "));
        Assert.IsNull(PropertyEdits.SetVariantImage(document, "White", ""));
        Assert.AreEqual("K1.png", document.View!.Image);
        Assert.IsTrue(document.Layout!.Variants.ContainsKey(KeyboardLayoutType.ISO));
    }

    [TestMethod]
    public void VariantWithOnlyAnImageTest()
    {
        LayoutDocument document = new("Test", LayoutOrigin.Json, """{ "format": 2, "image": "K1.png", "variants": { "ISO": { "image": "K1-ISO.png" } } }""",
                                      null, null, [], new ImageLibrary()) { Variant = KeyboardLayoutType.ISO };

        // Without its image it changes nothing and is gone
        Assert.IsNull(PropertyEdits.SetVariantImage(document, null, ""));
        Assert.IsEmpty(document.Layout!.Variants);
        Assert.AreEqual(KeyboardLayoutType.Unknown, document.Variant);
    }

    [TestMethod]
    public void DeviceTest()
    {
        LayoutDocument document = Open();

        Assert.IsNull(PropertyEdits.SetText(document, DeviceText.Model, " K1 "));
        Assert.AreEqual("K1", document.Layout!.Model);
        Assert.IsNull(PropertyEdits.SetText(document, DeviceText.Model, " "));
        Assert.IsNull(document.Layout!.Model);

        Assert.IsNull(PropertyEdits.SetType(document, "keyboard, Mouse"));
        Assert.AreEqual(RGBDeviceType.Keyboard | RGBDeviceType.Mouse, document.Layout!.Type);
        Assert.AreEqual("'Keybord' is no device type. Did you mean 'Keyboard'?", PropertyEdits.SetType(document, "Keybord"));
        Assert.AreEqual("'1' is no device type.", PropertyEdits.SetType(document, "1"));

        Assert.IsNull(PropertyEdits.SetModels(document, "K1 Pro, K1 Wireless, k1 pro"));
        CollectionAssert.AreEqual(new[] { "K1 Pro", "K1 Wireless" }, document.Layout!.Models.ToArray());

        Assert.IsNull(PropertyEdits.SetUsbIds(document, "1532:0257, 1532:0258 1532:025a;1532:0257"));
        CollectionAssert.AreEqual(new[] { new UsbId(0x1532, 0x0257), new UsbId(0x1532, 0x0258), new UsbId(0x1532, 0x025A) }, document.Layout!.UsbIds.ToArray());
        Assert.AreEqual("'1532:257' is no USB id. Use the vendor and product id with 4 hex digits each, like 1532:0257.", PropertyEdits.SetUsbIds(document, "1532:0258, 1532:257"));
        Assert.HasCount(3, document.Layout!.UsbIds);
        Assert.IsNull(PropertyEdits.SetUsbIds(document, ""));
        Assert.IsTrue(document.Layout!.UsbIds.IsEmpty);

        Assert.IsNull(PropertyEdits.SetSize(document, false, "23u"));
        Assert.AreEqual(Snapping.Units(23, UNIT), document.Layout!.Width);
        Assert.IsNull(PropertyEdits.SetSize(document, false, ""));
        Assert.AreEqual(0, document.Layout!.Width);

        Assert.IsNull(PropertyEdits.SetUnit(document, "19 × 17"));
        Assert.AreEqual(new Size(19, 17), document.Layout!.Unit);
        Assert.IsNull(PropertyEdits.SetUnit(document, "18"));
        Assert.AreEqual(new Size(18, 18), document.Layout!.Unit);
        Assert.IsNotNull(PropertyEdits.SetUnit(document, "0"));
        Assert.IsNotNull(PropertyEdits.SetUnit(document, "1 2 3"));

        // The LEDs stay where they are
        Assert.AreEqual(20, Led(document, "Keyboard_B").X);
    }

    [TestMethod]
    public void SuggestionsTest()
    {
        string[] ids = [.. LedIdSuggestions.Find("keyboard_f1", null).Select(x => x.Value)];
        Assert.AreEqual("Keyboard_F1", ids[0]);
        Assert.Contains("Keyboard_F12", ids);

        // Also found inside the name
        Assert.Contains(new Suggestion("Keyboard_Escape"), LedIdSuggestions.Find("escape", null).ToArray());

        Assert.HasCount(5, LedIdSuggestions.Find("Led", null, 5));
    }

    [TestMethod]
    public void LayoutSuggestionsTest()
    {
        DeviceLayout layout = new()
        {
            Type = RGBDeviceType.Mouse,
            Leds = [new LedLayout { Id = "Mouse1" }, new LedLayout { Id = "Mouse2" }, new LedLayout { Id = "Logo" }, new LedLayout { Id = "Fan1" }]
        };

        // Without a text the next free ids of the mouse and the used fan first, then where every family starts
        ImmutableArray<Suggestion> all = LedIdSuggestions.Find("", layout);
        Assert.AreEqual(new Suggestion("Mouse3", "next free"), all[0]);
        Assert.AreEqual(new Suggestion("Fan2", "next free"), all[1]);
        Assert.AreEqual(new Suggestion("Mouse1", "to Mouse128"), all[2]);
        Assert.Contains(new Suggestion("LedStripe1", "to LedStripe2048"), all.ToArray());
        Assert.Contains(new Suggestion("Logo"), all.ToArray());
        Assert.AreEqual(1, all.Count(x => x.Value.StartsWith("Keyboard_", StringComparison.Ordinal)));
        Assert.AreEqual(all.Length, all.Select(x => x.Value).Distinct().Count());

        // With a text the free id first, used ones are marked
        ImmutableArray<Suggestion> mouse = LedIdSuggestions.Find("mouse", layout);
        Assert.AreEqual(new Suggestion("Mouse3", "next free"), mouse[0]);
        Assert.AreEqual(new Suggestion("Mouse1", "in use"), mouse[1]);
        Assert.AreEqual(new Suggestion("Mouse4"), mouse[3]);
        Assert.AreEqual(new Suggestion("Mouse3", "next free"), LedIdSuggestions.Find("Mouse3", layout)[0]);
        Assert.AreEqual(new Suggestion("Mousepad1"), LedIdSuggestions.Find("Mousep", layout)[0]);

        // Without a layout there is nothing free or used
        Assert.AreEqual(new Suggestion("Logo"), LedIdSuggestions.Find("", null)[0]);
    }

    #endregion
}
