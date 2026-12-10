using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Layout.Authoring;

namespace RGB.NET.Layout.Tool.Tests;

[TestClass]
public class LegacyLayoutConverterTest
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

    private static LedLayout ConvertLed(string customData)
        => LegacyLayoutConverter.Convert(Xml($"""<Led Id="Keyboard_A"><X>0</X><Y>0</Y><CustomData>{customData}</CustomData></Led>""")).Leds.Single();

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
    public void DeviceImageTest()
    {
        DeviceLayout layout = LegacyLayoutConverter.Convert(Xml("", "<CustomData><DeviceImage> Device.png </DeviceImage><Color>Red</Color></CustomData>"));

        Assert.AreEqual("Device.png", layout.Image);
        Assert.AreEqual("<CustomData><Color>Red</Color></CustomData>", ((XElement)layout.CustomData).ToString(SaveOptions.DisableFormatting));

        // An empty image is no image, nothing is left of the custom data
        layout = LegacyLayoutConverter.Convert(Xml("", "<CustomData><DeviceImage></DeviceImage></CustomData>"));
        Assert.IsNull(layout.Image);
        Assert.IsNull(layout.CustomData);
    }

    [TestMethod]
    public void UsbIdsAreKeptTest()
    {
        DeviceLayout layout = new() { UsbIds = [new UsbId(0x1234, 0x5678)], CustomData = XElement.Parse("<CustomData><DeviceImage>Device.png</DeviceImage></CustomData>") };

        DeviceLayout converted = LegacyLayoutConverter.Convert(layout);
        Assert.AreEqual("Device.png", converted.Image);
        CollectionAssert.AreEqual(new[] { new UsbId(0x1234, 0x5678) }, converted.UsbIds.ToArray());
    }

    [TestMethod]
    public void LedImagesTest()
    {
        // The image without a name is the default
        LedLayout led = ConvertLed("""<LogicalLayouts><LogicalLayout Name="DE" Image="A_DE.png" /><LogicalLayout Image="A.png" /><LogicalLayout Name="US" Image="A.png" /></LogicalLayouts>""");
        Assert.AreEqual("A.png", led.Image);
        CollectionAssert.AreEquivalent(new[] { "DE=A_DE.png" }, led.Images.Select(x => $"{x.Key}={x.Value}").ToArray());
        Assert.IsNull(led.CustomData);

        // Else the one most names use
        led = ConvertLed("""<LogicalLayouts><LogicalLayout Name="US" Image="B.png" /><LogicalLayout Name="DE" Image="A.png" /><LogicalLayout Name="FR" Image="A.png" /></LogicalLayouts>""");
        Assert.AreEqual("A.png", led.Image);
        CollectionAssert.AreEquivalent(new[] { "US=B.png" }, led.Images.Select(x => $"{x.Key}={x.Value}").ToArray());

        // Empty images show nothing and the first entry of a name was the one that was used
        led = ConvertLed("""<LogicalLayouts><LogicalLayout Name="US" Image="1.png" /><LogicalLayout Name="US" Image="2.png" /><LogicalLayout Name="DE" Image="" /></LogicalLayouts>""");
        Assert.AreEqual("1.png", led.Image);
        Assert.IsEmpty(led.Images);

        // Other custom data is kept
        led = ConvertLed("""<LogicalLayouts><LogicalLayout Image="A.png" /></LogicalLayouts><Color>Red</Color>""");
        Assert.AreEqual("A.png", led.Image);
        Assert.AreEqual("<CustomData><Color>Red</Color></CustomData>", ((XElement)led.CustomData).ToString(SaveOptions.DisableFormatting));
    }

    [TestMethod]
    [DataRow("""<LogicalLayouts><LogicalLayout Name="DE" Image="A.png" Color="Red" /></LogicalLayouts>""")]
    [DataRow("""<LogicalLayouts><LogicalLayout Name="DE" Image="A.png"><Color /></LogicalLayout></LogicalLayouts>""")]
    [DataRow("""<LogicalLayouts><Layout Name="DE" Image="A.png" /></LogicalLayouts>""")]
    [DataRow("""<LogicalLayouts Default="DE"><LogicalLayout Name="DE" Image="A.png" /></LogicalLayouts>""")]
    public void UnknownLogicalLayoutsTest(string customData)
    {
        // Only what is understood is converted
        LedLayout led = ConvertLed(customData);

        Assert.IsNull(led.Image);
        Assert.IsTrue(XNode.DeepEquals(XElement.Parse($"<CustomData>{customData}</CustomData>"), (XElement)led.CustomData));
    }

    [TestMethod]
    public void DuplicateLedsTest()
    {
        ConvertedLayout converted = LegacyLayoutConverter.Convert([new LegacyLayoutFile("K1", Xml("""<Led Id="Keyboard_A"><X>0</X><Y>0</Y></Led><Led Id="Keyboard_B" /><Led Id="Keyboard_A"><X>50</X><Y>0</Y></Led>"""))]).Single();

        // The last definition is the one that was applied
        CollectionAssert.AreEqual(new[] { "Keyboard_B", "Keyboard_A" }, converted.Layout.Leds.Select(x => x.Id).ToArray());
        Assert.AreEqual(50, converted.Layout.Leds[1].X);
        CollectionAssert.AreEqual(new[] { "The LED 'Keyboard_A' is defined more than once, the last definition is kept." }, converted.Notes.ToArray());
    }

    [TestMethod]
    public void MergeTest()
    {
        DeviceLayout ansi = Xml(ANSI_LEDS, name: "Test ANSI", author: "First");
        DeviceLayout iso = Xml(ISO_LEDS, name: "Test ISO", author: "Second");

        ImmutableArray<ConvertedLayout> result = LegacyLayoutConverter.Convert([new LegacyLayoutFile("K1-ISO", iso), new LegacyLayoutFile("K1-ANSI", ansi)]);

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
        ImmutableArray<ConvertedLayout> result = LegacyLayoutConverter.Convert([new LegacyLayoutFile("K1-ISO", Xml(ISO_LEDS)), new LegacyLayoutFile("K1", Xml(ANSI_LEDS))]);

        Assert.HasCount(1, result);
        Assert.AreEqual("K1", result[0].Name);
        CollectionAssert.AreEqual(new[] { "K1", "K1-ISO" }, result[0].Sources.ToArray());
        Assert.IsTrue(result[0].Layout.Variants.ContainsKey(KeyboardLayoutType.ISO));
    }

    [TestMethod]
    public void NotMergedTest()
    {
        ImmutableArray<ConvertedLayout> result = LegacyLayoutConverter.Convert([
            new LegacyLayoutFile("K1-ANSI", Xml(ANSI_LEDS, "<CustomData><DeviceImage>K1-ANSI.png</DeviceImage></CustomData>")),
            new LegacyLayoutFile("K1-ISO", Xml(ISO_LEDS, "<CustomData><DeviceImage>K1-ISO.png</DeviceImage></CustomData>")),
            new LegacyLayoutFile("K1-ABNT", Xml(ISO_LEDS, model: "K1 ABNT"))
        ]);

        // A variant cannot change the device, each file stays on its own
        CollectionAssert.AreEquivalent(new[] { "K1-ANSI", "K1-ISO", "K1-ABNT" }, result.Select(x => x.Name).ToArray());
        Assert.IsTrue(result.All(x => x.Layout.Variants.IsEmpty));
        CollectionAssert.AreEqual(new[] { "Not merged into 'K1': the device image differs ('K1-ANSI.png' and 'K1-ISO.png')." }, result.Single(x => x.Name == "K1-ISO").Notes.ToArray());
        CollectionAssert.AreEqual(new[] { "Not merged into 'K1': the model differs ('K1' and 'K1 ABNT')." }, result.Single(x => x.Name == "K1-ABNT").Notes.ToArray());
        Assert.IsEmpty(result.Single(x => x.Name == "K1-ANSI").Notes);
    }

    [TestMethod]
    public void NotGroupedTest()
    {
        // Only physical layouts are variants, a single file keeps its name
        ImmutableArray<ConvertedLayout> result = LegacyLayoutConverter.Convert([
            new LegacyLayoutFile("K1-UK", Xml(ISO_LEDS)),
            new LegacyLayoutFile("K1-US", Xml(ANSI_LEDS)),
            new LegacyLayoutFile("K2-ANSI", Xml(ANSI_LEDS))
        ]);

        CollectionAssert.AreEquivalent(new[] { "K1-UK", "K1-US", "K2-ANSI" }, result.Select(x => x.Name).ToArray());
        Assert.IsTrue(result.All(x => x.Notes.IsEmpty && x.Layout.Variants.IsEmpty));
    }

    #endregion
}
