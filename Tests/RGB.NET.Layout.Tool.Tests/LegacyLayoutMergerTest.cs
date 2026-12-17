using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Layout.Authoring;

namespace RGB.NET.Layout.Tool.Tests;

[TestClass]
public class LegacyLayoutMergerTest
{
    #region Constants

    private const string ANSI_LEDS = """
                                     <Led Id="Keyboard_A"><X>0</X><Y>0</Y></Led>
                                     <Led Id="Keyboard_B" />
                                     <Led Id="Keyboard_C" />
                                     <Led Id="Keyboard_Enter"><Width>2</Width></Led>
                                     """;

    private const string ISO_LEDS = """
                                    <Led Id="Keyboard_A"><X>0</X><Y>0</Y></Led>
                                    <Led Id="Keyboard_B" />
                                    <Led Id="Keyboard_NonUsTilde" />
                                    <Led Id="Keyboard_Enter"><Width>1.5</Width><Height>2</Height></Led>
                                    """;

    #endregion

    #region Helper

    private static DeviceLayout Xml(string leds, string data = "", string name = "Test", string author = "Author", string model = "K1")
        => LayoutFiles.Load(Encoding.UTF8.GetBytes($"""
                                                    <Device>
                                                      <Name>{name}</Name>
                                                      <Author>{author}</Author>
                                                      <Type>Keyboard</Type>
                                                      <Model>{model}</Model>
                                                      <Width>100</Width>
                                                      <Height>50</Height>
                                                      <Leds>{leds}</Leds>
                                                      {data}
                                                    </Device>
                                                    """), "test.xml", out _);

    private static void AssertSameGeometry(DeviceLayout expected, DeviceLayout actual)
    {
        Assert.HasCount(expected.Leds.Length, actual.Leds);
        foreach (LedLayout led in expected.Leds)
        {
            LedLayout other = actual.Leds.Single(x => x.Id == led.Id);
            Assert.AreEqual((led.X, led.Y, led.Width, led.Height, led.Shape, led.ShapeData), (other.X, other.Y, other.Width, other.Height, other.Shape, other.ShapeData), led.Id);
        }
    }

    #endregion

    #region Tests

    [TestMethod]
    public void DuplicateLedsTest()
    {
        ConvertedLayout converted = LegacyLayoutMerger.Merge([new LegacyLayoutFile("K1", Xml("""<Led Id="Keyboard_A"><X>0</X><Y>0</Y></Led><Led Id="Keyboard_B" /><Led Id="Keyboard_A"><X>50</X><Y>0</Y></Led>"""))]).Single();

        // The last definition is the one that was applied
        CollectionAssert.AreEqual(new[] { "Keyboard_B", "Keyboard_A" }, converted.Layout.Leds.Select(x => x.Id).ToArray());
        Assert.AreEqual(50, converted.Layout.Leds[1].X);
        CollectionAssert.AreEqual(new[] { "The LED 'Keyboard_A' is defined more than once, the last definition is kept." }, converted.Notes.ToArray());
    }

    [TestMethod]
    public void LeftOutEmptyImagesTest()
    {
        const string LEDS = """
                            <Led Id="Keyboard_A"><CustomData><LogicalLayouts><LogicalLayout Name="US" Image="A.png" /><LogicalLayout Name="DE" Image="" /></LogicalLayouts></CustomData></Led>
                            <Led Id="Keyboard_B"><CustomData><LogicalLayouts><LogicalLayout Name="US" Image="B.png" /><LogicalLayout Name="DE" Image="" /></LogicalLayouts></CustomData></Led>
                            """;

        ConvertedLayout converted = LegacyLayoutMerger.Merge([new LegacyLayoutFile("K1", Xml(LEDS))]).Single();

        CollectionAssert.AreEqual(new[] { "The empty image of 'DE' on 2 LEDs cannot be saved, 'DE' shows the image of these LEDs instead." }, converted.Notes.ToArray());
    }

    [TestMethod]
    public void MergeTest()
    {
        DeviceLayout ansi = Xml(ANSI_LEDS, name: "Test ANSI", author: "First");
        DeviceLayout iso = Xml(ISO_LEDS, name: "Test ISO", author: "Second");

        ImmutableArray<ConvertedLayout> result = LegacyLayoutMerger.Merge([new LegacyLayoutFile("K1-ISO", iso), new LegacyLayoutFile("K1-ANSI", ansi)]);

        Assert.HasCount(1, result);
        ConvertedLayout converted = result[0];
        Assert.AreEqual("K1", converted.Name);
        CollectionAssert.AreEqual(new[] { "K1-ANSI", "K1-ISO" }, converted.Sources.ToArray());
        CollectionAssert.AreEqual(new[]
                                  {
                                      "Merged 'K1-ANSI', 'K1-ISO' with the variants ISO.",
                                      "The name of 'K1-ANSI' is kept, 'K1-ISO' is named 'Test ISO'."
                                  }, converted.Notes.ToArray());

        DeviceLayout layout = converted.Layout;
        Assert.AreEqual("Test ANSI", layout.Name);
        Assert.AreEqual("First, Second", layout.Author);

        // Only the differences are in the variant
        LayoutVariant variant = layout.Variants[KeyboardLayoutType.ISO];
        CollectionAssert.AreEqual(new[] { "Keyboard_NonUsTilde", "Keyboard_Enter" }, variant.Leds.Select(x => x.Id).ToArray());
        CollectionAssert.AreEqual(new[] { "Keyboard_C" }, variant.RemovedLeds.ToArray());

        AssertSameGeometry(ansi, layout);
        AssertSameGeometry(iso, layout.GetVariant(KeyboardLayoutType.ISO));

        // And it survives saving
        using MemoryStream stream = new();
        DeviceLayoutSerializer.Save(layout, stream);
        DeviceLayout loaded = DeviceLayoutSerializer.Load(new MemoryStream(stream.ToArray()));
        AssertSameGeometry(ansi, loaded);
        AssertSameGeometry(iso, loaded.GetVariant(KeyboardLayoutType.ISO));
    }

    [TestMethod]
    public void BaseWithoutSuffixTest()
    {
        ImmutableArray<ConvertedLayout> result = LegacyLayoutMerger.Merge([new LegacyLayoutFile("K1-ISO", Xml(ISO_LEDS)), new LegacyLayoutFile("K1", Xml(ANSI_LEDS))]);

        Assert.HasCount(1, result);
        Assert.AreEqual("K1", result[0].Name);
        CollectionAssert.AreEqual(new[] { "K1", "K1-ISO" }, result[0].Sources.ToArray());
        Assert.IsTrue(result[0].Layout.Variants.ContainsKey(KeyboardLayoutType.ISO));
    }

    [TestMethod]
    public void NotMergedTest()
    {
        ImmutableArray<ConvertedLayout> result = LegacyLayoutMerger.Merge([
            new LegacyLayoutFile("K1-ANSI", Xml(ANSI_LEDS, "<CustomData><DeviceImage>K1-ANSI.png</DeviceImage></CustomData>")),
            new LegacyLayoutFile("K1-ISO", Xml(ISO_LEDS)),
            new LegacyLayoutFile("K1-ABNT", Xml(ISO_LEDS, model: "K1 ABNT"))
        ]);

        // A variant cannot change the device or leave out its image, each file stays on its own
        CollectionAssert.AreEquivalent(new[] { "K1-ANSI", "K1-ISO", "K1-ABNT" }, result.Select(x => x.Name).ToArray());
        Assert.IsTrue(result.All(x => x.Layout.Variants.IsEmpty));
        CollectionAssert.AreEqual(new[] { "Not merged into 'K1': the device image differs ('K1-ANSI.png' and none)." }, result.Single(x => x.Name == "K1-ISO").Notes.ToArray());
        CollectionAssert.AreEqual(new[] { "Not merged into 'K1': the model differs ('K1' and 'K1 ABNT')." }, result.Single(x => x.Name == "K1-ABNT").Notes.ToArray());
        Assert.IsEmpty(result.Single(x => x.Name == "K1-ANSI").Notes);
    }

    [TestMethod]
    public void DeviceImageOfTheVariantTest()
    {
        ConvertedLayout converted = LegacyLayoutMerger.Merge([
            new LegacyLayoutFile("K1-ANSI", Xml(ANSI_LEDS, "<CustomData><DeviceImage>K1-ANSI.png</DeviceImage></CustomData>")),
            new LegacyLayoutFile("K1-ISO", Xml(ISO_LEDS, "<CustomData><DeviceImage>K1-ISO.png</DeviceImage></CustomData>"))
        ]).Single();

        CollectionAssert.AreEqual(new[]
                                  {
                                      "Merged 'K1-ANSI', 'K1-ISO' with the variants ISO.",
                                      "The device image of 'K1-ISO' is the image of the variant ISO."
                                  }, converted.Notes.ToArray());
        Assert.AreEqual("K1-ANSI.png", converted.Layout.Image);
        Assert.AreEqual("K1-ISO.png", converted.Layout.GetVariant(KeyboardLayoutType.ISO).Image);

        // The same image is not repeated
        converted = LegacyLayoutMerger.Merge([
            new LegacyLayoutFile("K1-ANSI", Xml(ANSI_LEDS, "<CustomData><DeviceImage>K1.png</DeviceImage></CustomData>")),
            new LegacyLayoutFile("K1-ISO", Xml(ISO_LEDS, "<CustomData><DeviceImage>K1.png</DeviceImage></CustomData>"))
        ]).Single();
        Assert.IsFalse(converted.Layout.Variants[KeyboardLayoutType.ISO].HasImages);
    }

    [TestMethod]
    public void NotGroupedTest()
    {
        // Only physical layouts are variants, a single file keeps its name
        ImmutableArray<ConvertedLayout> result = LegacyLayoutMerger.Merge([
            new LegacyLayoutFile("K1-UK", Xml(ISO_LEDS)),
            new LegacyLayoutFile("K1-US", Xml(ANSI_LEDS)),
            new LegacyLayoutFile("K2-ANSI", Xml(ANSI_LEDS))
        ]);

        CollectionAssert.AreEquivalent(new[] { "K1-UK", "K1-US", "K2-ANSI" }, result.Select(x => x.Name).ToArray());
        Assert.IsTrue(result.All(x => x.Notes.IsEmpty && x.Layout.Variants.IsEmpty));
    }

    #endregion
}
