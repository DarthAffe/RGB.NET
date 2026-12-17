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

    private static LedLayout ConvertLed(string customData)
        => LegacyLayoutConverter.Convert(Xml($"""<Led Id="Keyboard_A"><X>0</X><Y>0</Y><CustomData>{customData}</CustomData></Led>""")).Leds.Single();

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
    #endregion
}
