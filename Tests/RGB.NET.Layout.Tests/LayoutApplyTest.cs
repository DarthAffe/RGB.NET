using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;

namespace RGB.NET.Layout.Tests;

[TestClass]
public class LayoutApplyTest
{
    #region Helper

    private static DeviceLayout LoadKeyboard() => DeviceLayoutSerializer.Load(Path.Combine(AppContext.BaseDirectory, "Layouts", "Keyboard.xml"));

    private static DeviceLayout Load(string xml)
    {
        using MemoryStream stream = new(Encoding.UTF8.GetBytes(xml));
        return DeviceLayoutSerializer.Load(stream);
    }

    #endregion

    #region LedId

    [TestMethod]
    [DataRow("Keyboard_Escape", LedId.Keyboard_Escape)]
    [DataRow("keyboard_escape", LedId.Keyboard_Escape)]
    [DataRow("KEYBOARD_F1", LedId.Keyboard_F1)]
    [DataRow(" Mouse1 ", LedId.Mouse1)]
    public void LedIdTest(string id, LedId expected)
    {
        Assert.AreEqual(expected, new LedLayout { Id = id }.LedId);
    }

    [TestMethod]
    [DataRow("NoLed")]
    [DataRow("Invalid")]
    [DataRow("1")]
    [DataRow("Keyboard_Escape, Keyboard_F1")]
    [DataRow("")]
    public void UnknownLedIdTest(string id)
    {
        Assert.IsNull(new LedLayout { Id = id }.LedId);
    }

    #endregion

    #region ApplyTo

    [TestMethod]
    public void ApplyToExistingLedsTest()
    {
        TestDevice device = TestDevice.Create(LedId.Keyboard_Escape, LedId.Keyboard_F1, LedId.Keyboard_Enter, LedId.Keyboard_F12);
        DeviceLayout layout = LoadKeyboard();

        layout.ApplyTo(device);

        Assert.AreEqual(new Size(120, 45.5f), device.Size);
        Assert.AreSame(layout.CustomData, device.LayoutMetadata);

        // LEDs that are not in the layout keep their placement, LEDs that are not on the device are not created
        Assert.HasCount(4, device.Leds);
        Assert.AreEqual(new Point(5, 5), device.Leds[LedId.Keyboard_Escape].Location);
        Assert.AreEqual(new Size(19, 19), device.Leds[LedId.Keyboard_Escape].Size);
        Assert.AreEqual(new Point(33.5f, 5), device.Leds[LedId.Keyboard_F1].Location);
        Assert.AreEqual(new Point(30, 0), device.Leds[LedId.Keyboard_F12].Location);
        Assert.AreEqual(new Size(10, 10), device.Leds[LedId.Keyboard_F12].Size);

        Led enter = device.Leds[LedId.Keyboard_Enter];
        Assert.AreEqual(new Point(5.5f, 26), enter.Location);
        Assert.AreEqual(new Size(28, 38), enter.Size);
        Assert.AreEqual(Shape.Custom, enter.Shape);
        Assert.AreEqual(layout.Leds[4].ShapeData, enter.ShapeData);
        Assert.IsNull(device.Leds[LedId.Keyboard_Escape].LayoutMetadata);
    }

    [TestMethod]
    public void CreateMissingLedsTest()
    {
        TestDevice device = TestDevice.Create(LedId.Keyboard_Escape, LedId.Keyboard_F12);
        DeviceLayout layout = LoadKeyboard();

        layout.ApplyTo(device, new LayoutApplyOptions { CreateMissingLeds = true });

        Assert.HasCount(7, device.Leds);
        Assert.AreEqual(new Point(5, 26), device.Leds[LedId.Keyboard_1].Location);
        Assert.AreEqual(new Size(28.5f, 19), device.Leds[LedId.Keyboard_1].Size);
        Assert.AreSame(layout.Leds[3].CustomData, device.Leds[LedId.Keyboard_1].LayoutMetadata);
        Assert.AreEqual(Shape.Circle, device.Leds[LedId.Keyboard_Custom1].Shape);

        // New LEDs get the slots after the existing ones, in layout order
        LedId[] expected = [LedId.Keyboard_Escape, LedId.Keyboard_F12, LedId.Keyboard_F1, LedId.Keyboard_F2, LedId.Keyboard_1, LedId.Keyboard_Enter, LedId.Keyboard_Custom1];
        CollectionAssert.AreEqual(expected, device.Leds.Select(x => x.Id).ToArray());
    }

    [TestMethod]
    public void RemoveExcessLedsTest()
    {
        TestDevice device = TestDevice.Create(LedId.Keyboard_Escape, LedId.Keyboard_F12, LedId.Keyboard_F1, LedId.Mouse1);
        Led f12 = device.Leds[LedId.Keyboard_F12];

        LoadKeyboard().ApplyTo(device, new LayoutApplyOptions { RemoveExcessLeds = true });

        CollectionAssert.AreEqual(new[] { LedId.Keyboard_Escape, LedId.Keyboard_F1 }, device.Leds.Select(x => x.Id).ToArray());
        Assert.AreEqual(-1, f12.Index);
    }

    [TestMethod]
    public void CreateAndRemoveTest()
    {
        TestDevice device = TestDevice.Create(LedId.Keyboard_Escape, LedId.Mouse1);

        LoadKeyboard().ApplyTo(device, new LayoutApplyOptions { CreateMissingLeds = true, RemoveExcessLeds = true });

        LedId[] expected = [LedId.Keyboard_Escape, LedId.Keyboard_F1, LedId.Keyboard_F2, LedId.Keyboard_1, LedId.Keyboard_Enter, LedId.Keyboard_Custom1];
        CollectionAssert.AreEqual(expected, device.Leds.Select(x => x.Id).ToArray());
    }

    [TestMethod]
    public void OneChangeTest()
    {
        TestDevice device = TestDevice.Create(LedId.Keyboard_Escape, LedId.Mouse1);
        int ledsChanged = 0;
        LedsChangedEventArgs args = null;
        device.LedsChanged += (_, e) =>
        {
            ledsChanged++;
            args = e;
        };

        LoadKeyboard().ApplyTo(device, new LayoutApplyOptions { CreateMissingLeds = true, RemoveExcessLeds = true });

        Assert.AreEqual(1, ledsChanged);
        Assert.HasCount(5, args.Added);
        Assert.HasCount(1, args.Removed);
    }

    [TestMethod]
    public void UnknownLedIdsAreSkippedTest()
    {
        TestDevice device = TestDevice.Create(LedId.Keyboard_Escape);
        DeviceLayout layout = Load("""
                                   <Device>
                                     <Leds>
                                       <Led Id="NoLed"><X>50</X></Led>
                                       <Led Id="keyboard_escape"><X>+</X></Led>
                                     </Leds>
                                   </Device>
                                   """);

        layout.ApplyTo(device, new LayoutApplyOptions { CreateMissingLeds = true, RemoveExcessLeds = true });

        // The unknown LED still is the reference of the relative position
        Assert.HasCount(1, device.Leds);
        Assert.AreEqual(new Point(69, 0), device.Leds[LedId.Keyboard_Escape].Location);
    }

    [TestMethod]
    public void LedListedTwiceGetsItsLastEntryTest()
    {
        TestDevice device = TestDevice.Create();
        DeviceLayout layout = Load("""
                                   <Device>
                                     <Leds>
                                       <Led Id="Keyboard_A"><X>10</X><Width>5</Width></Led>
                                       <Led Id="Keyboard_A"><X>50</X><Width>8</Width></Led>
                                     </Leds>
                                   </Device>
                                   """);

        layout.ApplyTo(device, new LayoutApplyOptions { CreateMissingLeds = true });

        Assert.HasCount(1, device.Leds);
        Assert.AreNotEqual(layout.Leds[0].Width, layout.Leds[1].Width);
        Assert.AreEqual(new Point(layout.Leds[1].X, layout.Leds[1].Y), device.Leds[LedId.Keyboard_A].Location);
        Assert.AreEqual(new Size(layout.Leds[1].Width, layout.Leds[1].Height), device.Leds[LedId.Keyboard_A].Size);
    }

    [TestMethod]
    public void LayoutWithoutSizeTest()
    {
        TestDevice device = TestDevice.Create(LedId.Keyboard_Escape);
        DeviceLayout layout = Load("""<Device><Leds><Led Id="Keyboard_Escape"><X>10</X><Y>5</Y></Led></Leds></Device>""");

        layout.ApplyTo(device);

        // The device keeps the size of its LEDs
        Assert.AreEqual(new Size(29, 24), device.Size);
    }

    [TestMethod]
    public void ApplyToBuilderJoinsTheRunningConfigurationTest()
    {
        TestDevice device = TestDevice.Create(LedId.Keyboard_Escape, LedId.Keyboard_F12);
        int ledsChanged = 0;
        LedsChangedEventArgs args = null;
        device.LedsChanged += (_, e) =>
        {
            ledsChanged++;
            args = e;
        };

        device.ConfigureLeds(leds =>
        {
            leds.Add(LedId.Mouse1, new Point(200, 0), new Size(10, 10));
            LoadKeyboard().ApplyTo(leds, new LayoutApplyOptions { CreateMissingLeds = true });
        });

        Assert.AreEqual(1, ledsChanged);
        LedId[] expected = [LedId.Keyboard_Escape, LedId.Keyboard_F12, LedId.Mouse1, LedId.Keyboard_F1, LedId.Keyboard_F2, LedId.Keyboard_1, LedId.Keyboard_Enter, LedId.Keyboard_Custom1];
        CollectionAssert.AreEqual(expected, device.Leds.Select(x => x.Id).ToArray());
        CollectionAssert.AreEqual(expected[2..], args.Added.Select(x => x.Id).ToArray());
        Assert.AreEqual(new Size(120, 45.5f), device.Size);

        // Excess LEDs include the ones added earlier in the same call
        device.ConfigureLeds(leds =>
        {
            leds.Add(LedId.Mouse2, new Point(), new Size(1));
            LoadKeyboard().ApplyTo(leds, new LayoutApplyOptions { RemoveExcessLeds = true });
        });

        CollectionAssert.AreEqual(expected[3..].Prepend(LedId.Keyboard_Escape).ToArray(), device.Leds.Select(x => x.Id).ToArray());
    }

    [TestMethod]
    public void ApplyArgumentsTest()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ((DeviceLayout)null).ApplyTo(TestDevice.Create()));
        Assert.ThrowsExactly<ArgumentNullException>(() => new DeviceLayout().ApplyTo((IRGBDevice)null));
        Assert.ThrowsExactly<ArgumentNullException>(() => new DeviceLayout().ApplyTo((LedCollection.Builder)null));
        Assert.ThrowsExactly<ArgumentNullException>(() => TestDevice.Create().ConfigureLeds(leds => ((DeviceLayout)null).ApplyTo(leds)));
    }

    #endregion

    #region CustomData

    [TestMethod]
    public void GetCustomDataTest()
    {
        DeviceLayout layout = new() { CustomData = new XElement("CustomData", new XElement("Image", "device.png")) };

        Assert.AreEqual("device.png", layout.GetCustomData(x => (string)x.Element("Image")));
        Assert.IsNull(new DeviceLayout().GetCustomData(x => (string)x.Element("Image")));
        Assert.AreEqual(0, new DeviceLayout().GetCustomData(x => (int)x.Element("Count")));
    }

    [TestMethod]
    public void GetCustomDataArgumentsTest()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ((DeviceLayout)null).GetCustomData(x => x));
        Assert.ThrowsExactly<ArgumentNullException>(() => new DeviceLayout().GetCustomData<string>(null));
    }

    #endregion

    #region UseLayouts

    [TestMethod]
    public void UseLayoutsAppliesTheResolvedLayoutTest()
    {
        TestDevice withLayout = TestDevice.Create(new TestDeviceInfo(), "1", LedId.Keyboard_Escape);
        TestDevice withoutLayout = TestDevice.Create(new TestDeviceInfo(), "2", LedId.Keyboard_Escape);
        DeviceIdLayoutResolver resolver = new();
        resolver.Set(withLayout.Id, new DeviceLayout { Width = 50, Height = 20 });
        int previousCalls = 0;

        ProviderAttachOptions options = new() { DeviceAdding = _ => previousCalls++ };
        Assert.AreSame(options, options.UseLayouts(resolver));
        options.DeviceAdding!(withLayout);
        options.DeviceAdding(withoutLayout);

        Assert.AreEqual(2, previousCalls);
        Assert.AreEqual(new Size(50, 20), withLayout.Size);
        Assert.AreEqual(new Size(10, 10), withoutLayout.Size);
    }

    [TestMethod]
    public void UseLayoutsArgumentsTest()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ((ProviderAttachOptions)null).UseLayouts(new DeviceIdLayoutResolver()));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ProviderAttachOptions().UseLayouts(null));
    }

    #endregion
}
