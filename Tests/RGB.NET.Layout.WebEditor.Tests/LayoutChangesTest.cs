using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Tests;

[TestClass]
public class LayoutChangesTest
{
    #region Constants

    // ISO replaces B, adds D and removes C
    private const string JSON = """
                                { "format": 2, "leds": [
                                  { "id": "Keyboard_A", "x": 0, "y": 0 },
                                  { "id": "Keyboard_B", "x": 20, "y": 0 },
                                  { "id": "Keyboard_C", "x": 40, "y": 0 }
                                ],
                                "variants": { "ISO": {
                                  "leds": [ { "id": "Keyboard_B", "x": 20, "y": 10, "w": 30 }, { "id": "Keyboard_D", "x": 60, "y": 0 } ],
                                  "remove": [ "Keyboard_C" ] } } }
                                """;

    private const KeyboardLayoutType BASE = KeyboardLayoutType.Unknown;
    private const KeyboardLayoutType ISO = KeyboardLayoutType.ISO;

    #endregion

    #region Helper

    private static DeviceLayout Load() => DeviceLayoutSerializer.Load(new MemoryStream(Encoding.UTF8.GetBytes(JSON)));

    private static LedLayout Led(DeviceLayout layout, string id) => layout.Leds.Single(x => x.Id == id);

    private static LedLayout VariantLed(DeviceLayout layout, string id) => layout.Variants[ISO].Leds.Single(x => x.Id == id);

    private static string[] Ids(DeviceLayout layout, KeyboardLayoutType variant) => [.. layout.GetVariant(variant).Leds.Select(x => x.Id)];

    #endregion

    #region Tests

    [TestMethod]
    public void KeepsOtherPropertiesTest()
    {
        DeviceLayout layout = Load() with { Name = "Test", Source = "test.json", CustomData = "device", Image = "Device.png", UsbIds = [new UsbId(0x1234, 0x0001)] };
        LedLayout led = Led(layout, "Keyboard_A") with { CustomData = "led", Image = "A.png" };
        LayoutVariant variant = layout.Variants[ISO] with { Image = "ISO.png" };
        layout = layout with { Leds = layout.Leds.SetItem(0, led), Variants = layout.Variants.SetItem(ISO, variant) };

        DeviceLayout moved = LayoutChanges.Move(layout, ISO, ["Keyboard_A", "Keyboard_D"], 5, 0);
        Assert.AreEqual(layout with { Leds = moved.Leds, Variants = moved.Variants }, moved);
        Assert.AreEqual(led with { X = 5 }, moved.Leds[0]);
        Assert.AreEqual(variant with { Leds = moved.Variants[ISO].Leds }, moved.Variants[ISO]);

        DeviceLayout renamed = LayoutChanges.Rename(layout, "Keyboard_A", "Keyboard_E");
        Assert.AreEqual(layout with { Leds = renamed.Leds, Variants = renamed.Variants }, renamed);
        Assert.AreEqual(led with { Id = "Keyboard_E" }, renamed.Leds[0]);
    }

    [TestMethod]
    public void SourceTest()
    {
        DeviceLayout layout = Load();

        Assert.AreEqual(LedSource.Base, LayoutChanges.GetSource(layout, BASE, "Keyboard_B"));
        Assert.AreEqual(LedSource.Base, LayoutChanges.GetSource(layout, ISO, "keyboard_a"));
        Assert.AreEqual(LedSource.Replaced, LayoutChanges.GetSource(layout, ISO, "Keyboard_B"));
        Assert.AreEqual(LedSource.Added, LayoutChanges.GetSource(layout, ISO, "Keyboard_D"));
        Assert.IsNull(LayoutChanges.GetSource(layout, ISO, "Keyboard_C"));
        Assert.IsNull(LayoutChanges.GetSource(layout, BASE, "Keyboard_D"));

        // A variant the layout does not have shows the layout
        Assert.AreEqual(LedSource.Base, LayoutChanges.GetSource(layout, KeyboardLayoutType.JIS, "Keyboard_C"));
    }

    [TestMethod]
    public void ChangeLedsTest()
    {
        DeviceLayout layout = Load();

        // The LEDs are changed where they are defined
        DeviceLayout changed = LayoutChanges.ChangeLeds(layout, ISO, ["Keyboard_A", "Keyboard_B"], x => x with { Height = 5 });
        Assert.AreEqual(5, Led(changed, "Keyboard_A").Height);
        Assert.AreEqual(Led(layout, "Keyboard_B").Height, Led(changed, "Keyboard_B").Height);
        Assert.AreEqual(5, VariantLed(changed, "Keyboard_B").Height);
        Assert.AreSame(VariantLed(layout, "Keyboard_D"), VariantLed(changed, "Keyboard_D"));

        // The layout itself has no variant LEDs
        changed = LayoutChanges.ChangeLeds(layout, BASE, ["Keyboard_B", "Keyboard_D"], x => x with { Height = 5 });
        Assert.AreEqual(5, Led(changed, "Keyboard_B").Height);
        Assert.AreSame(layout.Variants[ISO], changed.Variants[ISO]);

        // Values of the layout are kept
        Assert.AreEqual(layout.Unit, changed.Unit);
    }

    [TestMethod]
    public void MoveTest()
    {
        DeviceLayout layout = LayoutChanges.Move(Load(), BASE, ["Keyboard_A"], Snapping.Units(0.75, 19.05f), Snapping.Units(0.5, 19.05f));
        layout = LayoutChanges.Move(layout, BASE, ["Keyboard_A"], Snapping.Units(0.5, 19.05f), 0);

        // No float next to it, it is written as units again
        Assert.AreEqual(Snapping.Units(1.25, 19.05f), Led(layout, "Keyboard_A").X);
        Assert.AreEqual(Snapping.Units(0.5, 19.05f), Led(layout, "Keyboard_A").Y);
    }

    [TestMethod]
    public void AddTest()
    {
        DeviceLayout layout = Load();
        LedLayout c = new() { Id = "Keyboard_C", X = 40, Y = 20, Width = 10, Height = 10 };
        LedLayout e = new() { Id = "Keyboard_E", X = 80, Y = 0, Width = 10, Height = 10 };

        // Added again, the variant replaces the removed LED
        DeviceLayout changed = LayoutChanges.Add(layout, ISO, [c]);
        Assert.IsEmpty(changed.Variants[ISO].RemovedLeds);
        Assert.AreEqual(20, changed.GetVariant(ISO).Leds.Single(x => x.Id == "Keyboard_C").Y);
        Assert.HasCount(3, changed.Leds);

        changed = LayoutChanges.Add(layout, BASE, [e]);
        CollectionAssert.AreEqual(new[] { "Keyboard_A", "Keyboard_B", "Keyboard_C", "Keyboard_E" }, Ids(changed, BASE));
        CollectionAssert.AreEqual(new[] { "Keyboard_A", "Keyboard_B", "Keyboard_E", "Keyboard_D" }, Ids(changed, ISO));
    }

    [TestMethod]
    public void RemoveTest()
    {
        DeviceLayout layout = Load();

        // Deleted from the layout, nothing is left to remove for the variant
        DeviceLayout changed = LayoutChanges.Remove(layout, BASE, ["Keyboard_C", "Keyboard_B"]);
        CollectionAssert.AreEqual(new[] { "Keyboard_A" }, Ids(changed, BASE));
        Assert.IsEmpty(changed.Variants[ISO].RemovedLeds);

        // The variant keeps its own one
        CollectionAssert.AreEqual(new[] { "Keyboard_A", "Keyboard_B", "Keyboard_D" }, Ids(changed, ISO));

        // A variant removes LEDs of the layout and deletes its own ones
        changed = LayoutChanges.Remove(layout, ISO, ["Keyboard_A", "Keyboard_B", "Keyboard_D"]);
        Assert.IsEmpty(Ids(changed, ISO));
        Assert.IsEmpty(changed.Variants[ISO].Leds);
        CollectionAssert.AreEquivalent(new[] { "Keyboard_A", "Keyboard_B", "Keyboard_C" }, changed.Variants[ISO].RemovedLeds.ToArray());
        CollectionAssert.AreEqual(new[] { "Keyboard_A", "Keyboard_B", "Keyboard_C" }, Ids(changed, BASE));
    }

    [TestMethod]
    public void RenameTest()
    {
        DeviceLayout layout = LayoutChanges.Rename(Load(), "keyboard_b", "Keyboard_X");
        layout = LayoutChanges.Rename(layout, "Keyboard_C", "Keyboard_Y");

        // Everywhere, so the variant still replaces and removes the same LEDs
        CollectionAssert.AreEqual(new[] { "Keyboard_A", "Keyboard_X", "Keyboard_Y" }, Ids(layout, BASE));
        CollectionAssert.AreEqual(new[] { "Keyboard_X", "Keyboard_D" }, layout.Variants[ISO].Leds.Select(x => x.Id).ToArray());
        CollectionAssert.AreEqual(new[] { "Keyboard_Y" }, layout.Variants[ISO].RemovedLeds.ToArray());
        Assert.AreEqual(30, layout.GetVariant(ISO).Leds.Single(x => x.Id == "Keyboard_X").Width);
    }

    [TestMethod]
    public void ReplaceRestoreTest()
    {
        DeviceLayout layout = Load();

        // An own copy, the one of the variant is kept
        DeviceLayout changed = LayoutChanges.Replace(layout, ISO, ["Keyboard_A", "Keyboard_B"]);
        CollectionAssert.AreEqual(new[] { "Keyboard_B", "Keyboard_D", "Keyboard_A" }, changed.Variants[ISO].Leds.Select(x => x.Id).ToArray());
        Assert.AreEqual(30, VariantLed(changed, "Keyboard_B").Width);
        Assert.AreEqual(LedSource.Replaced, LayoutChanges.GetSource(changed, ISO, "Keyboard_A"));

        // Only LEDs the layout has are restored
        changed = LayoutChanges.Restore(changed, ISO, ["Keyboard_A", "Keyboard_B", "Keyboard_D"]);
        CollectionAssert.AreEqual(new[] { "Keyboard_D" }, changed.Variants[ISO].Leds.Select(x => x.Id).ToArray());
        Assert.AreEqual(Led(layout, "Keyboard_B").Width, changed.GetVariant(ISO).Leds.Single(x => x.Id == "Keyboard_B").Width);

        Assert.AreSame(layout, LayoutChanges.Replace(layout, BASE, ["Keyboard_A"]));
    }

    #endregion
}
