using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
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

    [TestMethod]
    public void LedIdNamesTest()
    {
        Assert.IsTrue(LedIdNames.TryGet(" keyboard_escape ", out LedId id));
        Assert.AreEqual(LedId.Keyboard_Escape, id);
        Assert.IsTrue(LedIdNames.TryGetName("KEYBOARD_F1", out string name));
        Assert.AreEqual(nameof(LedId.Keyboard_F1), name);

        Assert.IsFalse(LedIdNames.TryGet("Invalid", out _));
        Assert.IsFalse(LedIdNames.TryGetName("NoLed", out _));
        Assert.DoesNotContain(nameof(LedId.Invalid), LedIdNames.Names);
        Assert.AreEqual(nameof(LedId.Logo), LedIdNames.Names[0]);

        Assert.ThrowsExactly<ArgumentNullException>(() => LedIdNames.TryGet(null, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => LedIdNames.TryGetName(null, out _));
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
    public void NoHandlerRunsInsideTheLayoutLockTest()
    {
        TestDevice device = TestDevice.Create(LedId.Keyboard_Escape, LedId.Keyboard_Enter);
        List<string> raised = [];
        void Raised(string name)
        {
            Assert.IsFalse(device.LayoutLock.IsHeldByCurrentThread, $"{name} was raised inside the layout lock.");
            raised.Add(name);
        }

        device.PropertyChanged += (_, e) => Raised($"Device {e.PropertyName}");
        device.LedsChanged += (_, _) => Raised("LedsChanged");
        foreach (Led led in device.Leds)
            led.PropertyChanged += (_, e) => Raised($"{led.Id} {e.PropertyName}");

        LoadKeyboard().ApplyTo(device, new LayoutApplyOptions { CreateMissingLeds = true });

        CollectionAssert.IsSubsetOf(new[] { "Device Size", "Keyboard_Escape Location", "Keyboard_Enter Shape", "Keyboard_Enter ShapeData", "LedsChanged" }, raised);
    }

    [TestMethod]
    public void AFailedConfigurationKeepsTheOldLayoutTest()
    {
        TestDevice device = TestDevice.Create(LedId.Keyboard_Escape, LedId.Keyboard_Enter);
        Led enter = device.Leds[LedId.Keyboard_Enter];
        object deviceMetadata = new();
        object ledMetadata = new();
        device.LayoutMetadata = deviceMetadata;
        enter.LayoutMetadata = ledMetadata;
        Size size = device.Size;
        Point location = enter.Location;
        int notifications = 0;
        device.PropertyChanged += (_, _) => notifications++;
        enter.PropertyChanged += (_, _) => notifications++;

        Assert.ThrowsExactly<InvalidOperationException>(() => device.ConfigureLeds(leds =>
        {
            LoadKeyboard().ApplyTo(leds);
            throw new InvalidOperationException();
        }));

        Assert.AreEqual(size, device.Size);
        Assert.AreSame(deviceMetadata, device.LayoutMetadata);
        Assert.AreEqual(location, enter.Location);
        Assert.AreEqual(Shape.Rectangle, enter.Shape);
        Assert.IsNull(enter.ShapeData);
        Assert.AreSame(ledMetadata, enter.LayoutMetadata);
        Assert.AreEqual(0, notifications);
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

    #region Variants

    private static DeviceLayout CreateVariantLayout() => new()
    {
        Leds =
        [
            new LedLayout { Id = "Keyboard_Escape", X = 0, Width = 10, Height = 10 },
            new LedLayout { Id = "Keyboard_F1", X = 10, Width = 10, Height = 10 },
            new LedLayout { Id = "Keyboard_F2", X = 20, Width = 10, Height = 10 }
        ],
        Variants = ImmutableDictionary<KeyboardLayoutType, LayoutVariant>.Empty.Add(KeyboardLayoutType.ISO, new LayoutVariant
        {
            Leds =
            [
                new LedLayout { Id = "Keyboard_NonUsBackslash", X = 40, Width = 10, Height = 10 },
                new LedLayout { Id = "keyboard_f1", X = 15, Width = 5, Height = 10 }
            ],
            RemovedLeds = ["Keyboard_F2"]
        })
    };

    [TestMethod]
    public void GetVariantTest()
    {
        DeviceLayout layout = CreateVariantLayout();

        DeviceLayout iso = layout.GetVariant(KeyboardLayoutType.ISO);

        // Replaced LEDs keep their place, added LEDs follow in the order of the variant
        CollectionAssert.AreEqual(new[] { "Keyboard_Escape", "keyboard_f1", "Keyboard_NonUsBackslash" }, iso.Leds.Select(x => x.Id).ToArray());
        Assert.AreEqual(15, iso.Leds[1].X);
        Assert.IsEmpty(iso.Variants);
    }

    [TestMethod]
    public void GetVariantWithoutMatchTest()
    {
        DeviceLayout layout = CreateVariantLayout();

        Assert.AreSame(layout, layout.GetVariant(KeyboardLayoutType.ANSI));
        Assert.AreSame(layout, layout.GetVariant(KeyboardLayoutType.Unknown));
    }

    [TestMethod]
    public void GetVariantKeepsTheDevicePropertiesTest()
    {
        DeviceLayout layout = new()
        {
            Source = "test.json",
            Name = "Test",
            Description = "Test",
            Author = "RGB.NET",
            Vendor = "RGB.NET",
            Model = "Test",
            Models = ["Test 2"],
            UsbIds = [new UsbId(0x1234, 0x0001)],
            Type = RGBDeviceType.Keyboard,
            Shape = Shape.Custom,
            ShapeData = "M 0,0 L 1,1 Z",
            Width = 100,
            Height = 50,
            Unit = new Size(19, 19),
            Image = "device.png",
            Images = ImmutableDictionary<string, string>.Empty.Add("DE", "device-de.png"),
            CustomData = new XElement("CustomData"),
            Leds = [new LedLayout { Id = "Keyboard_Escape" }],
            Variants = ImmutableDictionary<KeyboardLayoutType, LayoutVariant>.Empty.Add(KeyboardLayoutType.ISO, new LayoutVariant())
        };
        DeviceLayout defaults = new();

        DeviceLayout iso = layout.GetVariant(KeyboardLayoutType.ISO);

        foreach (PropertyInfo property in typeof(DeviceLayout).GetProperties())
        {
            if (property.Name is nameof(DeviceLayout.Leds) or nameof(DeviceLayout.Variants)) continue;

            // A property that is not set above would not show a missing copy
            Assert.AreNotEqual(property.GetValue(defaults), property.GetValue(layout), $"{property.Name} is not set in the test.");
            Assert.AreEqual(property.GetValue(layout), property.GetValue(iso), property.Name);
        }
    }

    [TestMethod]
    public void GetVariantReplacesTheImagesTest()
    {
        DeviceLayout layout = new()
        {
            Image = "ansi.png",
            Images = ImmutableDictionary<string, string>.Empty.Add("White", "ansi-white.png"),
            Variants = ImmutableDictionary<KeyboardLayoutType, LayoutVariant>.Empty.Add(KeyboardLayoutType.ISO, new LayoutVariant { Image = "iso.png" })
        };

        DeviceLayout iso = layout.GetVariant(KeyboardLayoutType.ISO);

        // The named images belong to the image they replace
        Assert.AreEqual("iso.png", iso.Image);
        Assert.IsEmpty(iso.Images);
    }

    [TestMethod]
    [DataRow(KeyboardLayoutType.ISO, 15f, false)]
    [DataRow(KeyboardLayoutType.ANSI, 10f, true)]
    [DataRow(KeyboardLayoutType.Unknown, 10f, true)]
    public void ApplyToUsesTheKeyboardVariantTest(KeyboardLayoutType layoutType, float expectedF1, bool hasF2)
    {
        TestDevice device = TestDevice.Create(new TestDeviceInfo { Layout = layoutType }, "test", LedId.Keyboard_Escape, LedId.Keyboard_F1, LedId.Keyboard_F2);

        CreateVariantLayout().ApplyTo(device, new LayoutApplyOptions { CreateMissingLeds = true, RemoveExcessLeds = true });

        Assert.AreEqual(expectedF1, device.Leds[LedId.Keyboard_F1].Location.X);
        Assert.AreEqual(hasF2, device.Leds[LedId.Keyboard_F2] != null);
        Assert.AreEqual(!hasF2, device.Leds[LedId.Keyboard_NonUsBackslash] != null);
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
