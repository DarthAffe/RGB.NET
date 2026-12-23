using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;

namespace RGB.NET.Layout.Tests;

[TestClass]
public class DeviceLayoutLoadTest
{
    #region Helper

    private static string LayoutPath(string name) => Path.Combine(AppContext.BaseDirectory, "Layouts", name);

    private static DeviceLayout Load(string xml, string sourceName = "test.xml")
    {
        using MemoryStream stream = new(Encoding.UTF8.GetBytes(xml));
        return DeviceLayoutSerializer.Load(stream, sourceName);
    }

    private static LayoutError LoadError(string xml)
        => Assert.ThrowsExactly<LayoutException>(() => Load(xml)).Error;

    private static LedLayout LoadSecondLed(string x, string width = "5mm")
    {
        DeviceLayout layout = Load($"""
                                    <Device>
                                      <Leds>
                                        <Led Id="Led1"><X>10</X><Width>20mm</Width></Led>
                                        <Led Id="Led2"><X>{x}</X><Width>{width}</Width></Led>
                                      </Leds>
                                    </Device>
                                    """);
        return layout.Leds[1];
    }

    #endregion

    #region Files

    [TestMethod]
    public void LoadFileTest()
    {
        DeviceLayout layout = DeviceLayoutSerializer.Load(LayoutPath("Keyboard.xml"));

        Assert.AreEqual("Test Keyboard", layout.Name);
        Assert.AreEqual("Hand-written keyboard layout for the layout tests", layout.Description);
        Assert.AreEqual("RGB.NET", layout.Author);
        Assert.AreEqual("RGB.NET", layout.Vendor);
        Assert.AreEqual("Test Keyboard", layout.Model);
        Assert.AreEqual(RGBDeviceType.Keyboard, layout.Type);
        Assert.AreEqual(Shape.Rectangle, layout.Shape);
        Assert.AreEqual(120, layout.Width);
        Assert.AreEqual(45.5f, layout.Height);
        Assert.AreEqual(new Size(19, 19), layout.Unit);
        Assert.AreEqual(LayoutPath("Keyboard.xml"), layout.Source);
        Assert.AreEqual("Keyboard.png", (string)((XElement)layout.CustomData)?.Element("DeviceImage"));

        Assert.HasCount(6, layout.Leds);
        string[] ids = ["Keyboard_Escape", "Keyboard_F1", "Keyboard_F2", "Keyboard_1", "Keyboard_Enter", "Keyboard_Custom1"];
        for (int i = 0; i < ids.Length; i++)
            Assert.AreEqual(ids[i], layout.Leds[i].Id);

        // (x, y, width, height)
        (float, float, float, float)[] bounds = [(5, 5, 19, 19), (33.5f, 5, 19, 19), (52.5f, 5, 19, 19), (5, 26, 28.5f, 19), (5.5f, 26, 28, 38), (-5.5f, 26, 10, 10)];
        for (int i = 0; i < bounds.Length; i++)
        {
            LedLayout led = layout.Leds[i];
            Assert.AreEqual(bounds[i], (led.X, led.Y, led.Width, led.Height), led.Id);
        }

        Assert.AreEqual("1.png", (string)((XElement)layout.Leds[3].CustomData)?.Element("Image"));
        Assert.IsNull(layout.Leds[0].CustomData);

        Assert.AreEqual(Shape.Custom, layout.Leds[4].Shape);
        Assert.AreEqual("M 0,0 L 1,0 L 1,1 L 0.25,1 L 0.25,0.5 L 0,0.5 Z", layout.Leds[4].ShapeData);
        Assert.AreEqual(Shape.Circle, layout.Leds[5].Shape);
        Assert.IsNull(layout.Leds[5].ShapeData);
    }

    [TestMethod]
    public void TryLoadFileTest()
    {
        Assert.IsTrue(DeviceLayoutSerializer.TryLoad(LayoutPath("Keyboard.xml"), out DeviceLayout layout, out LayoutError error));
        Assert.IsNotNull(layout);
        Assert.IsNull(error);
        Assert.HasCount(6, layout.Leds);
    }

    [TestMethod]
    public void TryLoadInvalidFileTest()
    {
        string path = LayoutPath("Invalid.xml");

        Assert.IsFalse(DeviceLayoutSerializer.TryLoad(path, out DeviceLayout layout, out LayoutError error));
        Assert.IsNull(layout);
        Assert.AreEqual(path, error.Source);
        Assert.AreEqual(6, error.Line);
        Assert.AreEqual(8, error.Position);
        Assert.Contains("'abc'", error.Message);
    }

    [TestMethod]
    public void TryLoadMissingFileTest()
    {
        string path = LayoutPath("Missing.xml");

        Assert.IsFalse(DeviceLayoutSerializer.TryLoad(path, out DeviceLayout layout, out LayoutError error));
        Assert.IsNull(layout);
        Assert.AreEqual(path, error.Source);
        Assert.AreEqual(0, error.Line);
    }

    [TestMethod]
    public void LoadInvalidFileTest()
    {
        string path = LayoutPath("Invalid.xml");

        LayoutException exception = Assert.ThrowsExactly<LayoutException>(() => DeviceLayoutSerializer.Load(path));
        Assert.AreEqual(path, exception.Error.Source);
        Assert.StartsWith($"{path}(6,8): ", exception.Message);
    }

    [TestMethod]
    public void LoadMissingFileTest()
    {
        Assert.ThrowsExactly<FileNotFoundException>(() => DeviceLayoutSerializer.Load(LayoutPath("Missing.xml")));
    }

    #endregion

    #region Values

    [TestMethod]
    public void DefaultsTest()
    {
        DeviceLayout layout = Load("""<Device><Leds><Led Id="Led1" /><Led Id="Led2" /></Leds></Device>""");

        Assert.IsNull(layout.Name);
        Assert.AreEqual(RGBDeviceType.None, layout.Type);
        Assert.AreEqual(Shape.Rectangle, layout.Shape);
        Assert.AreEqual(new Size(19, 19), layout.Unit);
        Assert.AreEqual("test.xml", layout.Source);
        Assert.IsNull(layout.CustomData);
        Assert.IsTrue(layout.Models.IsEmpty);
        Assert.IsEmpty(layout.Images);
        Assert.IsEmpty(layout.Variants);

        LedLayout first = layout.Leds[0];
        Assert.AreEqual(Shape.Rectangle, first.Shape);
        Assert.IsNull(first.ShapeData);
        Assert.AreEqual((0f, 0f, 19f, 19f), (first.X, first.Y, first.Width, first.Height));

        // The default x is "+", LEDs without a position are placed in a row
        LedLayout second = layout.Leds[1];
        Assert.AreEqual((19f, 0f), (second.X, second.Y));
    }

    [TestMethod]
    public void EmptyDeviceTest()
    {
        DeviceLayout layout = Load("<Device />");

        Assert.IsTrue(layout.Leds.IsEmpty);
        Assert.AreEqual(Shape.Rectangle, layout.Shape);
    }

    [TestMethod]
    [DataRow("=", 10f)]
    [DataRow("+", 30f)]
    [DataRow("+2", 32f)]
    [DataRow("+ 2", 32f)]
    [DataRow("+-2", 28f)]
    [DataRow("-", 5f)]
    [DataRow("-2", 3f)]
    [DataRow("~", 25f)]
    [DataRow("~2", 23f)]
    [DataRow("7.5", 7.5f)]
    [DataRow(" 7.5 ", 7.5f)]
    [DataRow("", 0f)]
    public void RelativePositionTest(string x, float expected)
    {
        // The previous LED is at 10 with a width of 20, this one is 5 wide
        LedLayout led = LoadSecondLed(x);

        Assert.AreEqual(expected, led.X);
    }

    [TestMethod]
    [DataRow("12mm", 12f)]
    [DataRow("12MM", 12f)]
    [DataRow("12 mm", 12f)]
    [DataRow("2", 38f)]
    [DataRow("0.5", 9.5f)]
    [DataRow("", 0f)]
    public void SizeTest(string width, float expected)
    {
        LedLayout led = LoadSecondLed("+", width);

        Assert.AreEqual(expected, led.Width);
    }

    [TestMethod]
    public void UnitsAfterLedsTest()
    {
        DeviceLayout layout = Load("""
                                   <Device>
                                     <Leds>
                                       <Led Id="Led1"><Width>2</Width><Height>3</Height></Led>
                                     </Leds>
                                     <LedUnitWidth>10</LedUnitWidth>
                                     <LedUnitHeight>5</LedUnitHeight>
                                   </Device>
                                   """);

        Assert.AreEqual((20f, 15f), (layout.Leds[0].Width, layout.Leds[0].Height));
    }

    [TestMethod]
    [DataRow("Circle", Shape.Circle, null)]
    [DataRow("circle", Shape.Circle, null)]
    [DataRow("Rectangle", Shape.Rectangle, null)]
    [DataRow("Custom", Shape.Custom, null)]
    [DataRow("M 0,0 L 1,1 Z", Shape.Custom, "M 0,0 L 1,1 Z")]
    [DataRow("5", Shape.Custom, "5")]
    public void LedShapeTest(string value, Shape expectedShape, string expectedData)
    {
        DeviceLayout layout = Load($"""<Device><Leds><Led Id="Led1"><Shape>{value}</Shape></Led></Leds></Device>""");

        Assert.AreEqual(expectedShape, layout.Leds[0].Shape);
        Assert.AreEqual(expectedData, layout.Leds[0].ShapeData);
    }

    [TestMethod]
    public void DeviceTypeFlagsTest()
    {
        Assert.AreEqual(RGBDeviceType.Keyboard | RGBDeviceType.Mouse, Load("<Device><Type>Keyboard Mouse</Type></Device>").Type);
        Assert.AreEqual(RGBDeviceType.Mouse, Load("<Device><Type> mouse </Type></Device>").Type);
    }

    [TestMethod]
    public void SkipsUnknownElementsTest()
    {
        DeviceLayout layout = Load("""
                                   <Device xmlns:x="urn:test">
                                     <Lighting>Key</Lighting>
                                     <x:Name>Other</x:Name>
                                     <Name>Test</Name>
                                     <LedImageLayouts>
                                       <LedImageLayout Layout="Default"><LedImages><LedImage Id="Led1" Image="1.png" /></LedImages></LedImageLayout>
                                     </LedImageLayouts>
                                     <Leds>
                                       <Other />
                                       <Led Id="Led1"><Unknown><X>99</X></Unknown><X>1</X></Led>
                                     </Leds>
                                   </Device>
                                   """);

        Assert.AreEqual("Test", layout.Name);
        Assert.HasCount(1, layout.Leds);
        Assert.AreEqual(1, layout.Leds[0].X);
    }

    [TestMethod]
    public void CustomDataTest()
    {
        DeviceLayout layout = Load("""
                                   <Device>
                                     <CustomData><Image>device.png</Image><Count>3</Count></CustomData>
                                     <Leds><Led Id="Led1"><CustomData Note="test" /></Led></Leds>
                                   </Device>
                                   """);

        XElement customData = Assert.IsInstanceOfType<XElement>(layout.CustomData);
        Assert.AreEqual("CustomData", customData.Name.LocalName);
        Assert.AreEqual("device.png", (string)customData.Element("Image"));
        Assert.AreEqual(3, (int)customData.Element("Count"));
        Assert.AreEqual("test", (string)((XElement)layout.Leds[0].CustomData)?.Attribute("Note"));
    }

    [TestMethod]
    public void DeepCustomDataTest()
    {
        static string Nested(int depth) => string.Concat(Enumerable.Repeat("<A>", depth)) + string.Concat(Enumerable.Repeat("</A>", depth));

        // Saved as JSON the deepest data still has to be readable
        DeviceLayout layout = Load($"<Device><Leds><Led Id=\"Led1\"><CustomData>{Nested(16)}</CustomData></Led></Leds></Device>");
        using MemoryStream stream = new();
        DeviceLayoutSerializer.Save(layout, stream);
        Assert.HasCount(1, DeviceLayoutSerializer.Load(new MemoryStream(stream.ToArray()), "test.json").Leds);

        LayoutError error = LoadError($"<Device>\n  <CustomData>{Nested(1_000)}</CustomData>\n</Device>");
        Assert.AreEqual((2, 4), (error.Line, error.Position));
        Assert.AreEqual("'CustomData' is nested deeper than 16 elements.", error.Message);
    }

    [TestMethod]
    public void DefaultLedsTest()
    {
        Assert.IsTrue(new DeviceLayout { Leds = default }.Leds.IsEmpty);
    }

    #endregion

    #region Errors

    [TestMethod]
    public void MalformedXmlTest()
    {
        LayoutError error = LoadError("""
                                      <Device>
                                        <Name>Test</Name>
                                        <Leds>
                                      </Device>
                                      """);

        Assert.AreEqual("test.xml", error.Source);
        Assert.AreEqual(4, error.Line);
        Assert.IsGreaterThan(0, error.Position);
    }

    [TestMethod]
    public void WrongRootTest()
    {
        LayoutError error = LoadError("<Layout />");

        Assert.AreEqual(1, error.Line);
        Assert.Contains("'Device'", error.Message);
    }

    [TestMethod]
    [DataRow("<Width>wide</Width>", "'wide'")]
    [DataRow("<LedUnitHeight>NaN</LedUnitHeight>", "'NaN'")]
    [DataRow("<Type>Toaster</Type>", "'Toaster'")]
    [DataRow("<Shape>Triangle</Shape>", "'Triangle'")]
    public void InvalidDeviceValueTest(string element, string expectedText)
    {
        LayoutError error = LoadError($"""
                                       <Device>
                                         <Name>Test</Name>
                                         {element}
                                       </Device>
                                       """);

        Assert.AreEqual(3, error.Line);
        Assert.AreEqual(4, error.Position);
        Assert.Contains(expectedText, error.Message);
    }

    [TestMethod]
    [DataRow("<X>=5</X>", "'X'")]
    [DataRow("<Y>+a</Y>", "'Y'")]
    [DataRow("<Width>1,5</Width>", "'Width'")]
    [DataRow("<Height>5cm</Height>", "'Height'")]
    public void InvalidLedValueTest(string element, string expectedName)
    {
        LayoutError error = LoadError($"""
                                       <Device>
                                         <Leds>
                                           <Led Id="Led1" />
                                           <Led Id="Led2">
                                             {element}
                                           </Led>
                                         </Leds>
                                       </Device>
                                       """);

        Assert.AreEqual(5, error.Line);
        Assert.AreEqual(8, error.Position);
        Assert.Contains(expectedName, error.Message);
    }

    [TestMethod]
    [DataRow("<X>+3e38</X>", "'X'")]
    [DataRow("<Y>-3e38</Y>", "'Y'")]
    [DataRow("<Width>3e38</Width>", "'Width'")]
    public void InfiniteLedValueTest(string element, string expectedName)
    {
        LayoutError error = LoadError($"""
                                       <Device>
                                         <Leds>
                                           <Led Id="Led1"><X>3e38</X><Y>-3e38</Y></Led>
                                           <Led Id="Led2">
                                             {element}
                                           </Led>
                                         </Leds>
                                       </Device>
                                       """);

        Assert.AreEqual((5, 8), (error.Line, error.Position));
        Assert.Contains(expectedName, error.Message);
    }

    [TestMethod]
    public void MissingLedIdTest()
    {
        LayoutError error = LoadError("""
                                      <Device>
                                        <Leds>
                                          <Led><X>1</X></Led>
                                        </Leds>
                                      </Device>
                                      """);

        Assert.AreEqual(3, error.Line);
        Assert.AreEqual(6, error.Position);
    }

    [TestMethod]
    public void NestedElementInValueTest()
    {
        LayoutError error = LoadError("""
                                      <Device>
                                        <Name><First>Test</First></Name>
                                      </Device>
                                      """);

        Assert.AreEqual(2, error.Line);
    }

    [TestMethod]
    public void ErrorToStringTest()
    {
        Assert.AreEqual("test.xml(3,4): Invalid", new LayoutError("Invalid", "test.xml", 3, 4).ToString());
        Assert.AreEqual("test.xml: Invalid", new LayoutError("Invalid", "test.xml", 0, 0).ToString());
        Assert.AreEqual("(3,4): Invalid", new LayoutError("Invalid", null, 3, 4).ToString());
        Assert.AreEqual("Invalid", new LayoutError("Invalid", null, 0, 0).ToString());
    }

    #endregion
}
