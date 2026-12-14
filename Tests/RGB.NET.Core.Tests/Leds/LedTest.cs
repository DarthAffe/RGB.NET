using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Tests.TestDevices;

namespace RGB.NET.Core.Tests.Leds;

[TestClass]
public class LedTest
{
    [TestMethod]
    public void ColorOverwritesInsteadOfBlending()
    {
        TestDevice device = TestDevice.CreateRow(1);
        Led led = device.Leds[0];

        led.Color = new Core.Color(1f, 1, 0, 0);
        led.Color = new Core.Color(0.5f, 0, 0, 1);

        Assert.AreEqual(new Core.Color(0.5f, 0, 0, 1), led.Color);
    }

    [TestMethod]
    public void ToStringContainsIdAndColor()
    {
        TestDevice device = TestDevice.Create(leds => leds.Add(LedId.Keyboard_Enter, new Point(0, 0), new Size(10, 10)));
        Led led = device.Leds[0];

        led.Color = Core.Color.FromRgb(255, 0, 0);

        Assert.AreEqual("Keyboard_Enter #FFFF0000", led.ToString());
    }

    [TestMethod]
    public void ColorIsWrittenToTheSlot()
    {
        TestDevice device = TestDevice.CreateRow(3);

        device.Leds[1].Color = new Core.Color(1f, 0, 1, 0);

        Assert.AreEqual(new Core.Color(1f, 0, 1, 0), device.Slots.Requested[1]);
        Assert.AreEqual(default(Core.Color), device.Slots.Requested[0]);
    }

    [TestMethod]
    public void RemovedLedIgnoresColors()
    {
        TestDevice device = TestDevice.CreateRow(2);
        Led led = device.Leds[0];
        device.ConfigureLeds(leds => leds.Remove(led.Id));

        led.Color = new Core.Color(1f, 1, 1, 1);

        Assert.AreEqual(-1, led.Index);
        Assert.AreEqual(Core.Color.Transparent, led.Color);
        Assert.AreEqual(default(Core.Color), device.Slots.Requested[0]);
    }

    [TestMethod]
    public void AbsoluteBoundaryFollowsDeviceLocation()
    {
        TestDevice device = TestDevice.Create(leds => leds.Add(LedId.Keyboard_A, new Point(1, 2), new Size(10, 10)));
        Led led = device.Leds[0];
        List<string> properties = [];
        led.PropertyChanged += (_, args) => properties.Add(args.PropertyName);

        device.Location = new Point(100, 200);

        Assert.AreEqual(new Rectangle(101, 202, 10, 10), led.AbsoluteBoundary);
        CollectionAssert.AreEqual(new[] { nameof(Led.AbsoluteBoundary) }, properties);
    }

    [TestMethod]
    public void AbsoluteBoundaryIsNotifiedOnceForLedChanges()
    {
        TestDevice device = TestDevice.Create(leds => leds.Add(LedId.Keyboard_A, new Point(1, 2), new Size(10, 10)));
        Led led = device.Leds[0];
        int count = 0;
        led.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(Led.AbsoluteBoundary)) count++; };

        device.ConfigureLeds(leds => leds.Place(led, new Point(5, 5), new Size(10, 10)));
        device.Scale = new Scale(2);

        Assert.AreEqual(2, count);
    }

    [TestMethod]
    public void PlaceChangesTheGeometryAndNotifiesAfterConfigureLeds()
    {
        TestDevice device = TestDevice.CreateRow(2);
        Led led = device.Leds[1];
        List<string> properties = [];
        bool notifiedInside = false;
        bool isConfiguring = false;
        led.PropertyChanged += (_, args) =>
        {
            properties.Add(args.PropertyName);
            notifiedInside |= isConfiguring;
        };

        device.ConfigureLeds(leds =>
        {
            isConfiguring = true;
            leds.Place(led, new Point(30, 5), new Size(20, 10));
            leds.Place(led, new Point(40, 5), new Size(20, 10));

            // Visible right away
            Assert.AreEqual(new Rectangle(40, 5, 20, 10), led.Boundary);
            isConfiguring = false;
        });

        Assert.IsFalse(notifiedInside);
        Assert.AreEqual(new Point(40, 5), led.Location);
        Assert.AreEqual(new Size(20, 10), led.Size);
        CollectionAssert.AreEquivalent(new[] { nameof(Led.Location), nameof(Led.Size), nameof(Led.ActualLocation), nameof(Led.ActualSize), nameof(Led.Boundary), nameof(Led.AbsoluteBoundary) },
                                       properties);
        Assert.AreEqual(new Size(60, 15), device.Size);
    }

    [TestMethod]
    public void PlaceOnlyAcceptsLedsOfTheBuilder()
    {
        TestDevice device = TestDevice.CreateRow(2);
        TestDevice other = TestDevice.CreateRow(1, hardwareKey: "other");
        Led removed = device.Leds[0];
        Led foreign = other.Leds[0];

        Assert.ThrowsExactly<ArgumentException>(() => device.ConfigureLeds(leds => leds.Place(foreign, new Point(), new Size(1))));
        Assert.ThrowsExactly<ArgumentException>(() => device.ConfigureLeds(leds =>
        {
            leds.Remove(removed.Id);
            leds.Place(removed, new Point(), new Size(1));
        }));

        // A LED added in the same call can be placed
        device.ConfigureLeds(leds => leds.Place(leds.Add(LedId.Keyboard_A, new Point(), new Size(1)), new Point(50, 0), new Size(5, 5)));
        Assert.AreEqual(new Point(50, 0), device.Leds[LedId.Keyboard_A]!.Location);

        LedCollection.Builder stale = null;
        device.ConfigureLeds(leds => stale = leds);
        Assert.ThrowsExactly<InvalidOperationException>(() => stale.Place(device.Leds[0], new Point(), new Size(1)));
    }

    [TestMethod]
    public void FailedConfigureLedsPutsPlacedLedsBack()
    {
        TestDevice device = TestDevice.CreateRow(2);
        Led led = device.Leds[1];
        int count = 0;
        led.PropertyChanged += (_, _) => count++;

        Assert.ThrowsExactly<InvalidOperationException>(() => device.ConfigureLeds(leds =>
        {
            leds.Place(led, new Point(50, 50), new Size(1));
            leds.Place(led, new Point(60, 60), new Size(2));
            throw new InvalidOperationException();
        }));

        Assert.AreEqual(new Point(10, 0), led.Location);
        Assert.AreEqual(new Size(10, 10), led.Size);
        Assert.AreEqual(new Rectangle(10, 0, 10, 10), led.Boundary);
        Assert.AreEqual(0, count);
        Assert.AreEqual(new Size(20, 10), device.Size);
    }

    [TestMethod]
    public void ShapeAndMetadataOfTheBuilderAreNotifiedAfterConfigureLedsAndPutBackIfItFails()
    {
        TestDevice device = TestDevice.CreateRow(2);
        Led led = device.Leds[1];
        object metadata = new();
        led.LayoutMetadata = metadata;
        List<(string property, bool isLockHeld)> notifications = [];
        led.PropertyChanged += (_, args) => notifications.Add((args.PropertyName, device.LayoutLock.IsHeldByCurrentThread));

        Assert.ThrowsExactly<InvalidOperationException>(() => device.ConfigureLeds(leds =>
        {
            leds.Place(led, new Point(10, 0), new Size(10, 10), Shape.Custom, "M0,0 L1,1");
            leds.SetMetadata(led, "new");
            throw new InvalidOperationException();
        }));

        Assert.AreEqual(Shape.Rectangle, led.Shape);
        Assert.IsNull(led.ShapeData);
        Assert.AreSame(metadata, led.LayoutMetadata);
        Assert.IsEmpty(notifications);

        device.ConfigureLeds(leds =>
        {
            leds.Place(led, new Point(10, 0), new Size(10, 10), Shape.Custom, "M0,0 L1,1");
            leds.SetMetadata(led, "new");

            // Visible right away
            Assert.AreEqual(Shape.Custom, led.Shape);
            Assert.AreEqual("new", led.LayoutMetadata);
        });

        Assert.AreEqual(Shape.Custom, led.Shape);
        Assert.AreEqual("M0,0 L1,1", led.ShapeData);
        CollectionAssert.AreEquivalent(new[] { nameof(Led.Shape), nameof(Led.ShapeData) }, notifications.Select(x => x.property).ToArray());
        Assert.IsFalse(notifications.Any(x => x.isLockHeld));
    }

    [TestMethod]
    public void ShapeSetOutsideOfConfigureLedsIsNotifiedOnce()
    {
        TestDevice device = TestDevice.CreateRow(1);
        Led led = device.Leds[0];
        List<string> properties = [];
        led.PropertyChanged += (_, args) => properties.Add(args.PropertyName);

        led.Shape = Shape.Circle;
        led.Shape = Shape.Circle;
        led.ShapeData = "M0,0";

        CollectionAssert.AreEqual(new[] { nameof(Led.Shape), nameof(Led.ShapeData) }, properties);
    }

    [TestMethod]
    public void NewLedsDoNotNotifyTheirShape()
    {
        TestDevice device = TestDevice.CreateRow(1);
        List<string> properties = [];

        device.ConfigureLeds(leds =>
        {
            Led led = leds.Add(LedId.Keyboard_A, new Point(20, 0), new Size(10, 10));
            led.PropertyChanged += (_, args) => properties.Add(args.PropertyName);
            leds.Place(led, new Point(30, 0), new Size(10, 10), Shape.Circle, null);
            led.ShapeData = "M0,0";
        });

        Assert.AreEqual(Shape.Circle, device.Leds[LedId.Keyboard_A]!.Shape);
        Assert.AreEqual("M0,0", device.Leds[LedId.Keyboard_A]!.ShapeData);
        Assert.IsEmpty(properties);
    }

    [TestMethod]
    public void PlacementOnlyKeepsTheSlotsAndSendsNothing()
    {
        using RGBSurface surface = new();
        TestDevice device = TestDevice.CreateRow(2);
        surface.Attach(device);
        device.Leds[0].Color = new Core.Color(1f, 1, 0, 0);
        device.Commit(false);
        device.TestQueue.Write();

        SlotSet slots = device.Slots;
        int ledsChanged = 0;
        device.LedsChanged += (_, _) => ledsChanged++;
        long version = surface.LayoutVersion;

        device.ConfigureLeds(leds => leds.Place(leds[LedId.Keyboard_Escape + 1]!, new Point(30, 0), new Size(10, 10)));

        Assert.AreSame(slots, device.Slots);
        Assert.AreEqual(0, ledsChanged);
        Assert.IsGreaterThan(version, surface.LayoutVersion);
        Assert.AreEqual(new Size(40, 10), device.Size);

        // No flush and the queue still knows the output
        device.Commit(false);
        Assert.IsNull(device.TestQueue.Write());
        device.Leds[0].Color = new Core.Color(1f, 0, 1, 0);
        device.Commit(false);
        TestBatch batch = device.TestQueue.Write();
        Assert.IsFalse(batch.IsFlush);
        Assert.HasCount(1, batch.Changed);
    }

    [TestMethod]
    public void LedsFollowARotatedDevice()
    {
        TestDevice device = TestDevice.Create(leds => leds.Add(LedId.Keyboard_A, new Point(0, 0), new Size(20, 10)));
        Led led = device.Leds[0];

        device.Rotation = new Rotation(90);

        // The device is 20x10, rotated around its center it is 10x20 and starts at its location again
        Assert.IsTrue(device.Boundary.IsCloseTo(new Rectangle(0, 0, 10, 20), 0.0001f));
        Assert.IsTrue(led.Boundary.IsCloseTo(new Rectangle(0, 0, 10, 20), 0.0001f));
        Assert.IsTrue(new Rectangle(led.ActualLocation, new Size()).IsCloseTo(new Rectangle(10, 0, 0, 0), 0.0001f));
        Assert.AreEqual(new Size(20, 10), led.ActualSize);
    }

    [TestMethod]
    public void RotatedBoundsMatchTheRotatedCorners()
    {
        Rectangle rect = new(3, 4, 20, 10);
        Point origin = new(7, 2);
        foreach (float degrees in new[] { 0f, 30f, 90f, 135f, 270f, 333.3f })
        {
            Rotation rotation = new(degrees);
            Assert.AreEqual(new Rectangle(rect.Rotate(rotation, origin)), rect.GetRotatedBounds(rotation, origin), $"{degrees}°");
        }
    }

    [TestMethod]
    public void RemovedLedStopsFollowingTheDevice()
    {
        TestDevice device = TestDevice.CreateRow(1);
        Led led = device.Leds[0];
        device.ConfigureLeds(leds => leds.Remove(led.Id));
        int count = 0;
        led.PropertyChanged += (_, _) => count++;

        device.Scale = new Scale(2);

        Assert.AreEqual(0, count);
        Assert.AreEqual(new Size(10, 10), led.ActualSize);
    }

    [TestMethod]
    public void LedsArePlacedBeforeTheMoveOfTheDeviceIsReported()
    {
        using RGBSurface surface = new();
        TestDevice device = TestDevice.Create(leds => leds.Add(LedId.Keyboard_A, new Point(1, 2), new Size(10, 10)));
        surface.Attach(device);
        Led led = device.Leds[0];
        Rectangle? boundaryOnReport = null;
        long versionOnReport = 0;
        device.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(IRGBDevice.Location)) return;

            boundaryOnReport = led.AbsoluteBoundary;
            versionOnReport = surface.LayoutVersion;
        };
        long version = surface.LayoutVersion;

        device.Location = new Point(100, 200);

        // The first notification after the lock already sees the new version, the LEDs have to be placed by then
        Assert.IsGreaterThan(version, versionOnReport);
        Assert.AreEqual(new Rectangle(101, 202, 10, 10), boundaryOnReport);
    }
}
