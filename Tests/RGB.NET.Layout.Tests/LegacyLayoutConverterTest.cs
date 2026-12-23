using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;

namespace RGB.NET.Layout.Tests;

[TestClass]
public class LegacyLayoutConverterTest
{
    #region Helper

    private static DeviceLayout Xml(string leds, string data = "")
    {
        using MemoryStream stream = new(Encoding.UTF8.GetBytes($"""
                                                                <Device>
                                                                  <Name>Test</Name>
                                                                  <Type>Keyboard</Type>
                                                                  <Model>K1</Model>
                                                                  <Width>100</Width>
                                                                  <Height>50</Height>
                                                                  <Leds>{leds}</Leds>
                                                                  {data}
                                                                </Device>
                                                                """));
        return DeviceLayoutSerializer.Load(stream, "test.xml");
    }

    private static LedLayout ConvertLed(string customData) => ConvertLeds(customData).Single();

    // One LED per logical layouts, Keyboard_A, Keyboard_B, ...
    private static LedLayout[] ConvertLeds(params string[] customData)
        => [.. LegacyLayoutConverter.Convert(Xml(string.Concat(customData.Select((x, i) => $"""<Led Id="Keyboard_{(char)('A' + i)}"><CustomData>{x}</CustomData></Led>""")))).Leds];

    private static string[] Images(LedLayout led) => [.. led.Images.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => $"{x.Key}={x.Value}")];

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

        // Else the one of the name the layout shows, the first if all LEDs have every name
        led = ConvertLed("""<LogicalLayouts><LogicalLayout Name="US" Image="B.png" /><LogicalLayout Name="DE" Image="A.png" /><LogicalLayout Name="FR" Image="A.png" /></LogicalLayouts>""");
        Assert.AreEqual("B.png", led.Image);
        CollectionAssert.AreEqual(new[] { "DE=A.png", "FR=A.png" }, Images(led));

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
    public void TheLayoutShowsOneLogicalLayoutTest()
    {
        // The most used image of the first LED would be UK, but every LED shows DE, the first of the names all LEDs have
        LedLayout[] leds = ConvertLeds("""<LogicalLayouts><LogicalLayout Name="DE" Image="A_DE.png" /><LogicalLayout Name="UK" Image="A.png" /><LogicalLayout Name="FR" Image="A.png" /></LogicalLayouts>""",
                                       """<LogicalLayouts><LogicalLayout Name="UK" Image="B.png" /><LogicalLayout Name="DE" Image="B_DE.png" /></LogicalLayouts>""");

        Assert.AreEqual("A_DE.png", leds[0].Image);
        CollectionAssert.AreEqual(new[] { "FR=A.png", "UK=A.png" }, Images(leds[0]));
        Assert.AreEqual("B_DE.png", leds[1].Image);
        CollectionAssert.AreEqual(new[] { "UK=B.png" }, Images(leds[1]));
    }

    [TestMethod]
    public void TheNameMostLedsHaveIsShownTest()
    {
        // A LED without that name keeps its own
        LedLayout[] leds = ConvertLeds("""<LogicalLayouts><LogicalLayout Name="US" Image="A_US.png" /><LogicalLayout Name="DE" Image="A_DE.png" /></LogicalLayouts>""",
                                       """<LogicalLayouts><LogicalLayout Name="DE" Image="B_DE.png" /></LogicalLayouts>""",
                                       """<LogicalLayouts><LogicalLayout Name="FR" Image="C_FR.png" /><LogicalLayout Name="BE" Image="C.png" /><LogicalLayout Name="CH" Image="C.png" /></LogicalLayouts>""");

        Assert.AreEqual("A_DE.png", leds[0].Image);
        CollectionAssert.AreEqual(new[] { "US=A_US.png" }, Images(leds[0]));
        Assert.AreEqual("B_DE.png", leds[1].Image);
        Assert.AreEqual("C.png", leds[2].Image);
        CollectionAssert.AreEqual(new[] { "FR=C_FR.png" }, Images(leds[2]));
    }

    [TestMethod]
    public void EmptyImagesTest()
    {
        // An empty image of the name the layout shows, or without a name, is no image
        LedLayout[] leds = ConvertLeds("""<LogicalLayouts><LogicalLayout Name="US" Image="" /><LogicalLayout Name="DE" Image="A_DE.png" /></LogicalLayouts>""",
                                       """<LogicalLayouts><LogicalLayout Name="US" Image="" /></LogicalLayouts>""",
                                       """<LogicalLayouts><LogicalLayout Image="" /><LogicalLayout Name="DE" Image="C_DE.png" /></LogicalLayouts>""");

        Assert.IsNull(leds[0].Image);
        CollectionAssert.AreEqual(new[] { "DE=A_DE.png" }, Images(leds[0]));
        Assert.IsNull(leds[1].Image);
        Assert.IsEmpty(leds[1].Images);
        Assert.IsNull(leds[1].CustomData);
        Assert.IsNull(leds[2].Image);
        CollectionAssert.AreEqual(new[] { "DE=C_DE.png" }, Images(leds[2]));

        // Another name cannot have no image, it shows the image of the LED
        LedLayout led = ConvertLed("""<LogicalLayouts><LogicalLayout Name="US" Image="A.png" /><LogicalLayout Name="DE" Image="" /></LogicalLayouts>""");
        Assert.AreEqual("A.png", led.Image);
        Assert.IsEmpty(led.Images);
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
        DeviceLayout layout = LegacyLayoutConverter.Convert(Xml("""<Led Id="Keyboard_A"><X>0</X><Y>0</Y></Led><Led Id="Keyboard_B" /><Led Id="Keyboard_A"><X>50</X><Y>0</Y></Led>"""));

        // The last definition is the one that was applied
        CollectionAssert.AreEqual(new[] { "Keyboard_B", "Keyboard_A" }, layout.Leds.Select(x => x.Id).ToArray());
        Assert.AreEqual(50, layout.Leds[1].X);
    }

    [TestMethod]
    public void JsonLayoutsAreKeptTest()
    {
        DeviceLayout layout = new() { Image = "Device.png", Leds = [new LedLayout { Id = "Keyboard_A", Image = "A.png", Images = ImmutableDictionary<string, string>.Empty.Add("DE", "A_DE.png") }] };

        DeviceLayout converted = LegacyLayoutConverter.Convert(layout);

        Assert.AreEqual("Device.png", converted.Image);
        Assert.AreSame(layout.Leds[0], converted.Leds.Single());
    }
    [TestMethod]
    public void KeepsEveryPropertyTest()
    {
        ImmutableDictionary<string, string> images = ImmutableDictionary<string, string>.Empty.Add("DE", "DE.png");
        LedLayout led = new() { Id = "Keyboard_A", Shape = Shape.Circle, ShapeData = "M0,0", X = 1, Y = 2, Width = 3, Height = 4, Image = "A.png", Images = images, CustomData = "led" };
        LayoutVariant variant = new() { Image = "ISO.png", Images = images, Leds = [led], RemovedLeds = ["Keyboard_B"] };
        DeviceLayout layout = new()
        {
            Source = "test.json",
            Name = "Name",
            Description = "Description",
            Author = "Author",
            Vendor = "Vendor",
            Model = "Model",
            Models = ["Model 2"],
            UsbIds = [new UsbId(0x1234, 0x0001)],
            Type = RGBDeviceType.Keyboard,
            Shape = Shape.Custom,
            ShapeData = "M0,0 L1,1 Z",
            Width = 100,
            Height = 50,
            Unit = new Size(19, 19),
            Image = "Device.png",
            Images = images,
            CustomData = "device",
            Leds = [led],
            Variants = ImmutableDictionary<KeyboardLayoutType, LayoutVariant>.Empty.Add(KeyboardLayoutType.ISO, variant)
        };

        // Nothing to convert, only the collections are new
        DeviceLayout converted = LegacyLayoutConverter.Convert(layout);
        LayoutVariant convertedVariant = converted.Variants[KeyboardLayoutType.ISO];
        Assert.AreEqual(layout with { Leds = converted.Leds, Variants = converted.Variants }, converted);
        Assert.AreEqual(variant with { Leds = convertedVariant.Leds }, convertedVariant);
        Assert.AreEqual(led, converted.Leds.Single());
        Assert.AreEqual(led, convertedVariant.Leds.Single());

        // A converted LED keeps the rest
        LedLayout legacy = led with
        {
            Image = null,
            Images = ImmutableDictionary<string, string>.Empty,
            CustomData = XElement.Parse("""<CustomData><LogicalLayouts><LogicalLayout Image="B.png" /></LogicalLayouts></CustomData>""")
        };
        LedLayout convertedLed = LegacyLayoutConverter.Convert(layout with { Leds = [legacy] }).Leds.Single();
        Assert.AreEqual(led with { Image = "B.png", Images = convertedLed.Images, CustomData = null }, convertedLed);
    }

    #endregion
}
