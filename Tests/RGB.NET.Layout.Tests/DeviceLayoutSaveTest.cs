using System;
using System.Collections.Immutable;
using System.IO;
using System.Text;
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

    private static DeviceLayout Load(string xml)
    {
        using MemoryStream stream = new(Encoding.UTF8.GetBytes(xml));
        return DeviceLayoutSerializer.Load(stream);
    }

    private static DeviceLayout RoundTrip(DeviceLayout layout) => Load(SaveToString(layout));

    private static DeviceLayout CreateCodeLayout() => new()
    {
        Name = "Test",
        Description = "Created in code",
        Author = "RGB.NET",
        Vendor = "RGB.NET",
        Model = "Test Device",
        Type = RGBDeviceType.Keyboard | RGBDeviceType.LedStripe,
        Shape = Shape.Circle,
        Width = 100.25f,
        Height = 1f / 3f,
        LedUnitWidth = 10,
        LedUnitHeight = 12.5f,
        CustomData = new XElement("CustomData", new XElement("Image", "device.png")),
        Leds =
        [
            new LedLayout { Id = "Led1", X = 0.1f, Y = 0.2f, Width = 0.3f, Height = 1f / 7f },
            new LedLayout { Id = "Led2", Shape = Shape.Circle, X = -5.5f, Y = 0, Width = 10, Height = 10 },
            new LedLayout { Id = "Led3", Shape = Shape.Custom, ShapeData = "M 0,0 L 1,1 Z", X = 0.001f, Y = -100, Width = 3, Height = 3 },
            new LedLayout { Id = "Led4", Shape = Shape.Custom, X = 1e7f, Y = 12345.678f, Width = 0, Height = 0, CustomData = new XElement("CustomData", new XAttribute("Note", "test")) }
        ]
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

    #endregion

    #region Round-trip

    [TestMethod]
    public void RoundTripFileTest()
    {
        DeviceLayout layout = DeviceLayoutSerializer.Load(LayoutPath("Keyboard.xml"));

        LayoutAssert.AreEqual(layout, RoundTrip(layout));
    }

    [TestMethod]
    public void RoundTripCodeLayoutTest()
    {
        DeviceLayout layout = CreateCodeLayout();
        DeviceLayout loaded = RoundTrip(layout);

        LayoutAssert.AreEqual(layout, loaded, compareDescriptive: false);
        Assert.IsNull(loaded.Leds[3].ShapeData);

        // a loaded layout is saved the same way again
        Assert.AreEqual(SaveToString(loaded), SaveToString(RoundTrip(loaded)));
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
        DeviceLayout layout = CreateRandomLayout(0, 1000);

        LayoutAssert.AreEqual(layout, RoundTrip(layout), compareDescriptive: false);
    }

    [TestMethod]
    public void RoundTripRandomNegativePositionsTest()
    {
        DeviceLayout layout = CreateRandomLayout(-1000, 0);
        DeviceLayout loaded = RoundTrip(layout);

        // written relative to the previous LED, so they can be off by one float step
        for (int i = 0; i < layout.Leds.Length; i++)
        {
            Assert.AreEqual(layout.Leds[i].X, loaded.Leds[i].X, 1e-4f);
            Assert.AreEqual(layout.Leds[i].Y, loaded.Leds[i].Y, 1e-4f);
            Assert.AreEqual(layout.Leds[i].Width, loaded.Leds[i].Width);
            Assert.AreEqual(layout.Leds[i].Height, loaded.Leds[i].Height);
        }
    }

    [TestMethod]
    public void ChangedPositionTest()
    {
        DeviceLayout original = DeviceLayoutSerializer.Load(LayoutPath("Keyboard.xml"));

        // F1 moves but keeps its descriptive "+9.5", F2 ("+") is placed after F1 and keeps its position
        LedLayout f1 = original.Leds[1];
        LedLayout movedF1 = new() { Id = f1.Id, X = 40, Y = f1.Y, Width = f1.Width, Height = f1.Height, DescriptiveX = f1.DescriptiveX, DescriptiveY = f1.DescriptiveY };
        DeviceLayout layout = new() { Leds = original.Leds.SetItem(1, movedF1), LedUnitWidth = original.LedUnitWidth, LedUnitHeight = original.LedUnitHeight };

        DeviceLayout loaded = RoundTrip(layout);

        Assert.AreEqual(40, loaded.Leds[1].X);
        Assert.AreEqual("40", loaded.Leds[1].DescriptiveX);
        Assert.AreEqual(52.5f, loaded.Leds[2].X);
        Assert.AreEqual("52.5", loaded.Leds[2].DescriptiveX);
        Assert.AreEqual("=", loaded.Leds[2].DescriptiveY);
        Assert.AreEqual("+2", loaded.Leds[3].DescriptiveY);
    }

    [TestMethod]
    public void ChangedUnitSizeTest()
    {
        DeviceLayout original = DeviceLayoutSerializer.Load(LayoutPath("Keyboard.xml"));
        DeviceLayout layout = new() { Leds = original.Leds, LedUnitWidth = 10, LedUnitHeight = original.LedUnitHeight };

        DeviceLayout loaded = RoundTrip(layout);

        // "1.5" units no longer match the width, "28mm" still does
        Assert.AreEqual(28.5f, loaded.Leds[3].Width);
        Assert.AreEqual("28.5mm", loaded.Leds[3].DescriptiveWidth);
        Assert.AreEqual("28mm", loaded.Leds[4].DescriptiveWidth);
    }

    [TestMethod]
    public void RenamedCustomDataTest()
    {
        DeviceLayout layout = new() { CustomData = new XElement("Data", new XAttribute("Version", 2), new XElement("Image", "device.png")) };

        DeviceLayout loaded = RoundTrip(layout);

        LayoutAssert.AreEqual(new XElement("CustomData", new XAttribute("Version", 2), new XElement("Image", "device.png")), loaded.CustomData);
    }

    #endregion

    #region Format

    [TestMethod]
    public void OutputFormatTest()
    {
        DeviceLayout layout = Load("""
                                   <Device>
                                     <Name>Test</Name>
                                     <Type>Keyboard Mouse</Type>
                                     <Width>20</Width>
                                     <Height>10.5</Height>
                                     <LedUnitWidth>10</LedUnitWidth>
                                     <CustomData><Image>test.png</Image></CustomData>
                                     <Leds>
                                       <Led Id="Led1" />
                                       <Led Id="Led2"><Shape>Circle</Shape><X>+2</X><Width>5mm</Width></Led>
                                       <Led Id="Led3"><Shape>M 0,0 L 1,1 Z</Shape><Y>+</Y><Height>1.0</Height></Led>
                                     </Leds>
                                   </Device>
                                   """);

        const string EXPECTED = """
                                <?xml version="1.0" encoding="utf-8"?>
                                <Device>
                                  <Name>Test</Name>
                                  <Type>Keyboard Mouse</Type>
                                  <Width>20</Width>
                                  <Height>10.5</Height>
                                  <LedUnitWidth>10</LedUnitWidth>
                                  <Leds>
                                    <Led Id="Led1" />
                                    <Led Id="Led2">
                                      <Shape>Circle</Shape>
                                      <X>+2</X>
                                      <Width>5mm</Width>
                                    </Led>
                                    <Led Id="Led3">
                                      <Shape>M 0,0 L 1,1 Z</Shape>
                                      <Y>+</Y>
                                    </Led>
                                  </Leds>
                                  <CustomData>
                                    <Image>test.png</Image>
                                  </CustomData>
                                </Device>
                                """;

        Assert.AreEqual(EXPECTED, SaveToString(layout).ReplaceLineEndings("\n"));
    }

    [TestMethod]
    public void NegativePositionFormatTest()
    {
        DeviceLayout layout = new() { Leds = [new LedLayout { Id = "Led1", X = 10, Width = 5, Height = 5 }, new LedLayout { Id = "Led2", X = -2.5f, Y = -1, Width = 5, Height = 5 }] };

        DeviceLayout loaded = RoundTrip(layout);

        // a negative number would be read as relative, so it's written as a gap to the previous LED
        Assert.AreEqual("+-17.5", loaded.Leds[1].DescriptiveX);
        Assert.AreEqual("+-6", loaded.Leds[1].DescriptiveY);
        Assert.AreEqual((-2.5f, -1f), (loaded.Leds[1].X, loaded.Leds[1].Y));
    }

    #endregion

    #region Files and Streams

    [TestMethod]
    public void SaveFileTest()
    {
        string path = Path.Combine(Path.GetTempPath(), $"RGB.NET.Layout.Tests.{Guid.NewGuid():N}.xml");
        try
        {
            // an existing longer file is replaced completely
            File.WriteAllText(path, new string('x', 100_000));

            DeviceLayout layout = DeviceLayoutSerializer.Load(LayoutPath("Keyboard.xml"));
            DeviceLayoutSerializer.Save(layout, path);

            LayoutAssert.AreEqual(layout, DeviceLayoutSerializer.Load(path));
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

        Assert.AreEqual((byte)'<', stream.ToArray()[0]);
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
