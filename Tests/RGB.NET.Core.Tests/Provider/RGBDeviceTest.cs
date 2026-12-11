using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Provider;
using RGB.NET.Core.Tests.TestDevices;

namespace RGB.NET.Core.Tests.Provider;

[TestClass]
public class RGBDeviceTest
{
    #region Test Types

    private sealed class HalfBrightness : IColorCorrection
    {
        public void Apply(in ColorCorrectionContext context, Span<Core.Color> colors) => colors.Multiply(0.5f);
    }

    private sealed class RecordingCorrection : IColorCorrection
    {
        public List<Core.Color[]> Calls { get; } = [];

        public void Apply(in ColorCorrectionContext context, Span<Core.Color> colors) => Calls.Add(colors.ToArray());
    }

    #endregion

    #region Constants

    private static readonly Core.Color BLACK = new(1f, 0, 0, 0);

    #endregion

    #region Methods

    private static Core.Color Snap(Core.Color color, int resolution = 255)
        => new(MathF.Round(color.A * resolution) / resolution, MathF.Round(color.R * resolution) / resolution,
               MathF.Round(color.G * resolution) / resolution, MathF.Round(color.B * resolution) / resolution);

    #endregion

    #region Tests

    [TestMethod]
    public void DeviceInterfaceCantBeImplementedOutsideOfCore()
    {
        PropertyInfo implementation = typeof(IRGBDevice).GetProperty(nameof(IRGBDevice.Implementation), BindingFlags.Instance | BindingFlags.NonPublic);

        Assert.IsNotNull(implementation);
        Assert.IsTrue(implementation.GetMethod.IsAssembly);
    }

    [TestMethod]
    public void AQueueCannotWriteTwoDevices()
    {
        TestDevice device = TestDevice.CreateRow(1);

        Assert.ThrowsExactly<ArgumentException>(() => TestDevice.CreateSharingQueue(device));
    }

    [TestMethod]
    public void HardwareKeysAreTheKeysOfTheQueue()
    {
        TestDevice device = TestDevice.CreateRow(2, id => id != LedId.Keyboard_F1);

        Assert.IsTrue(device.TryGetHardwareKey(LedId.Keyboard_Escape, out object key));
        Assert.AreEqual((int)LedId.Keyboard_Escape, key);
        Assert.IsFalse(device.TryGetHardwareKey(LedId.Keyboard_F1, out key));
        Assert.IsNull(key);
    }

    [TestMethod]
    public void InitializeCanOnlyBeCalledOnce()
    {
        TestDevice device = TestDevice.CreateRow(1);

        Assert.ThrowsExactly<InvalidOperationException>(device.Initialize);
    }

    [TestMethod]
    public void ConfigureLedsKeepsIdentityAndReassignsSlots()
    {
        TestDevice device = TestDevice.CreateRow(3);
        Led first = device.Leds[0];
        Led last = device.Leds[2];

        device.ConfigureLeds(leds =>
        {
            leds.Remove(LedId.Keyboard_Escape + 1);
            leds.Add(LedId.Keyboard_A, new Point(50, 0), new Size(10, 10));
        });

        Assert.HasCount(3, device.Leds);
        Assert.AreSame(first, device.Leds[0]);
        Assert.AreSame(last, device.Leds[1]);
        Assert.AreEqual(1, last.Index);
        Assert.AreEqual(LedId.Keyboard_A, device.Leds[2].Id);
        Assert.AreEqual(2, device.Leds[2].Index);
    }

    [TestMethod]
    public void ConfigureLedsKeepsTheColorsOfRemainingLeds()
    {
        TestDevice device = TestDevice.CreateRow(3);
        device.Leds[2].Color = new Core.Color(1f, 1, 0, 0);

        device.ConfigureLeds(leds => leds.Remove(LedId.Keyboard_Escape));

        Assert.AreEqual(new Core.Color(1f, 1, 0, 0), device.Leds[1].Color);
        Assert.AreEqual(default(Core.Color), device.Leds[0].Color);
    }

    [TestMethod]
    public void LedsChangedIsRaisedOnceWithTheChanges()
    {
        TestDevice device = TestDevice.CreateRow(2);
        Led removed = device.Leds[0];
        List<LedsChangedEventArgs> events = [];
        device.LedsChanged += (_, args) => events.Add(args);

        Led added = null;
        device.ConfigureLeds(leds =>
        {
            leds.Remove(removed.Id);
            added = leds.Add(LedId.Keyboard_A, new Point(), new Size(1));
            leds.Add(LedId.Keyboard_B, new Point(), new Size(1));
            leds.Remove(LedId.Keyboard_B);
        });

        LedsChangedEventArgs args = events.Single();
        Assert.AreSame(device, args.Device);
        CollectionAssert.AreEqual(new[] { added }, args.Added.ToArray());
        CollectionAssert.AreEqual(new[] { removed }, args.Removed.ToArray());
    }

    [TestMethod]
    public void FailedConfigureLedsChangesNothing()
    {
        TestDevice device = TestDevice.CreateRow(2);
        LedCollection before = device.Leds;
        Led added = null;
        int ledsChanged = 0;
        device.LedsChanged += (_, _) => ledsChanged++;

        Assert.ThrowsExactly<InvalidOperationException>(() => device.ConfigureLeds(leds =>
        {
            added = leds.Add(LedId.Keyboard_A, new Point(), new Size(1));
            throw new InvalidOperationException();
        }));

        Assert.AreSame(before, device.Leds);
        Assert.AreEqual(0, ledsChanged);

        int propertyChanged = 0;
        added.PropertyChanged += (_, _) => propertyChanged++;
        device.Scale = new Scale(2);
        Assert.AreEqual(0, propertyChanged);
    }

    [TestMethod]
    public void NestedConfigureLedsThrowsAndChangesNothing()
    {
        TestDevice device = TestDevice.CreateRow(2);
        LedCollection before = device.Leds;

        Assert.ThrowsExactly<InvalidOperationException>(() => device.ConfigureLeds(leds =>
        {
            leds.Add(LedId.Keyboard_A, new Point(), new Size(1));
            device.ConfigureLeds(inner => inner.Add(LedId.Keyboard_B, new Point(), new Size(1)));
        }));
        Assert.AreSame(before, device.Leds);

        // The outer call still works if it handles the inner one
        device.ConfigureLeds(leds =>
        {
            leds.Add(LedId.Keyboard_A, new Point(), new Size(1));
            Assert.ThrowsExactly<InvalidOperationException>(() => device.ConfigureLeds(inner => inner.Add(LedId.Keyboard_B, new Point(), new Size(1))));
        });
        CollectionAssert.AreEqual(new[] { LedId.Keyboard_Escape, LedId.Keyboard_Escape + 1, LedId.Keyboard_A }, device.Leds.Select(x => x.Id).ToArray());

        device.ConfigureLeds(leds => leds.Remove(LedId.Keyboard_A));
        Assert.HasCount(2, device.Leds);
    }

    [TestMethod]
    public void DeviceSizeFollowsLedBoundsUntilSet()
    {
        TestDevice device = TestDevice.Create(leds =>
        {
            leds.Add(LedId.Keyboard_A, new Point(0, 0), new Size(10, 10));
            leds.Add(LedId.Keyboard_B, new Point(20, 5), new Size(10, 10));
        });
        Assert.AreEqual(new Size(30, 15), device.Size);

        device.ConfigureLeds(leds => leds.Remove(LedId.Keyboard_B));
        Assert.AreEqual(new Size(10, 10), device.Size);

        device.Size = new Size(100, 50);
        device.ConfigureLeds(leds => leds.Add(LedId.Keyboard_C, new Point(200, 0), new Size(10, 10)));
        Assert.AreEqual(new Size(100, 50), device.Size);
    }

    [TestMethod]
    public void DeviceSizeIgnoresTheDeviceScale()
    {
        TestDevice device = TestDevice.CreateRow(1);

        device.Scale = new Scale(2);

        Assert.AreEqual(new Size(10, 10), device.Size);
        Assert.AreEqual(new Size(20, 20), device.ActualSize);
    }

    [TestMethod]
    public void DefaultPlacement()
    {
        TestDevice device = TestDevice.Create(_ => { });

        Assert.AreEqual(new Point(0, 0), device.Location);
        Assert.AreEqual(new Size(0, 0), device.Size);
        Assert.AreEqual(new Scale(1), device.Scale);
        Assert.AreEqual(new Rotation(0), device.Rotation);
        Assert.AreEqual(new Rectangle(0, 0, 0, 0), device.Boundary);
    }

    [TestMethod]
    public void BoundaryFollowsPlacement()
    {
        TestDevice device = TestDevice.Create(_ => { });

        device.Location = new Point(10, 20);
        device.Size = new Size(4, 2);
        device.Scale = new Scale(2, 3);

        Assert.AreEqual(new Size(8, 6), device.ActualSize);
        Assert.AreEqual(new Rectangle(10, 20, 8, 6), device.Boundary);
    }

    [TestMethod]
    public void RotationChangesOnlyTheBoundary()
    {
        TestDevice device = TestDevice.Create(_ => { });

        device.Location = new Point(10, 20);
        device.Size = new Size(20, 10);
        device.Rotation = new Rotation(90);

        Assert.AreEqual(new Point(10, 20), device.ActualLocation);
        Assert.AreEqual(new Size(20, 10), device.ActualSize);
        Assert.IsTrue(device.Boundary.IsCloseTo(new Rectangle(10, 20, 10, 20), 0.0001f));
    }

    [TestMethod]
    public void BoundaryIsNotifiedOnlyOnChange()
    {
        TestDevice device = TestDevice.Create(_ => { });
        device.Size = new Size(10, 10);
        int count = 0;
        device.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(IRGBDevice.Boundary)) count++; };

        device.Location = new Point(5, 5);
        device.Location = new Point(5, 5);
        device.Size = new Size(10, 10);

        Assert.AreEqual(1, count);
    }

    [TestMethod]
    public void PropertyChangedIsRaisedForChangedProperties()
    {
        TestDevice device = TestDevice.Create(_ => { });
        device.Size = new Size(10, 10);
        List<string> properties = [];
        device.PropertyChanged += (_, args) => properties.Add(args.PropertyName);

        device.Location = new Point(5, 5);

        CollectionAssert.AreEquivalent(new[] { nameof(IRGBDevice.Location), nameof(IRGBDevice.ActualLocation), nameof(IRGBDevice.Boundary) }, properties);
    }

    [TestMethod]
    public void PlacementNotificationsAreRaisedOutsideTheLock()
    {
        using RGBSurface surface = new();
        TestDevice device = TestDevice.CreateRow(1);
        surface.Attach(device);
        List<bool> lockHeld = [];
        device.PropertyChanged += (_, _) => lockHeld.Add(device.LayoutLock.IsHeldByCurrentThread);
        device.Leds[0].PropertyChanged += (_, _) => lockHeld.Add(device.LayoutLock.IsHeldByCurrentThread);
        surface.LayoutChanged += (_, _) => lockHeld.Add(device.LayoutLock.IsHeldByCurrentThread);

        device.Location = new Point(5, 5);

        Assert.IsNotEmpty(lockHeld);
        Assert.IsFalse(lockHeld.Any(x => x));
    }

    [TestMethod]
    public void PlacementSetInsideConfigureLedsIsReportedOnceItCompletes()
    {
        using RGBSurface surface = new();
        TestDevice device = TestDevice.CreateRow(1);
        surface.Attach(device);
        List<bool> layoutChanged = [];
        surface.LayoutChanged += (_, _) => layoutChanged.Add(device.LayoutLock.IsHeldByCurrentThread);

        device.ConfigureLeds(leds =>
        {
            leds.Device.Size = new Size(50, 50);
            leds.Place(leds[LedId.Keyboard_Escape]!, new Point(5, 5), new Size(10, 10));
            Assert.IsEmpty(layoutChanged);
        });

        CollectionAssert.AreEqual(new[] { false }, layoutChanged);
        Assert.AreEqual(new Size(50, 50), device.Size);
    }

    [TestMethod]
    public void DevicePropertiesSetInsideConfigureLedsAreNotifiedOnceItCompletes()
    {
        TestDevice device = TestDevice.CreateRow(1);
        List<(string property, bool isLockHeld)> notifications = [];
        device.PropertyChanged += (_, args) => notifications.Add((args.PropertyName, device.LayoutLock.IsHeldByCurrentThread));

        device.ConfigureLeds(leds =>
        {
            leds.Device.Size = new Size(50, 50);
            leds.Device.Size = new Size(60, 60);
            leds.Device.Location = new Point(5, 5);
            Assert.IsEmpty(notifications);
        });

        CollectionAssert.AreEquivalent(new[] { nameof(IRGBDevice.Location), nameof(IRGBDevice.Size), nameof(IRGBDevice.ActualLocation), nameof(IRGBDevice.ActualSize), nameof(IRGBDevice.Boundary) },
                                       notifications.Select(x => x.property).ToArray());
        Assert.IsFalse(notifications.Any(x => x.isLockHeld));
    }

    [TestMethod]
    public void SizeAndMetadataOfTheBuilderAreAppliedOnceConfigureLedsCompletes()
    {
        TestDevice device = TestDevice.CreateRow(1);
        object metadata = new();
        device.LayoutMetadata = metadata;
        List<string> properties = [];
        device.PropertyChanged += (_, args) => properties.Add(args.PropertyName);

        Assert.ThrowsExactly<InvalidOperationException>(() => device.ConfigureLeds(leds =>
        {
            leds.SetDeviceSize(new Size(50, 50));
            leds.SetMetadata("new");
            throw new InvalidOperationException();
        }));

        Assert.AreEqual(new Size(10, 10), device.Size);
        Assert.AreSame(metadata, device.LayoutMetadata);
        Assert.IsEmpty(properties);

        // The size is kept back until the end, so it isn't visible inside
        device.ConfigureLeds(leds =>
        {
            leds.SetDeviceSize(new Size(50, 50));
            leds.SetMetadata(null);
            Assert.AreEqual(new Size(10, 10), device.Size);
        });

        Assert.AreEqual(new Size(50, 50), device.Size);
        Assert.IsNull(device.LayoutMetadata);
        CollectionAssert.AreEquivalent(new[] { nameof(IRGBDevice.Size), nameof(IRGBDevice.ActualSize), nameof(IRGBDevice.Boundary), nameof(IRGBDevice.LayoutMetadata) }, properties);

        // Set like the property, it doesn't follow the LEDs anymore
        device.ConfigureLeds(leds => leds.Add(LedId.Keyboard_A, new Point(100, 0), new Size(10, 10)));
        Assert.AreEqual(new Size(50, 50), device.Size);
    }

    [TestMethod]
    public void SubmitSetsAllColors()
    {
        TestDevice device = TestDevice.CreateRow(2);

        device.Submit([new Core.Color(1f, 1, 0, 0), new Core.Color(1f, 0, 1, 0)]);

        Assert.AreEqual(new Core.Color(1f, 1, 0, 0), device.Leds[0].Color);
        Assert.AreEqual(new Core.Color(1f, 0, 1, 0), device.Leds[1].Color);
        Assert.ThrowsExactly<ArgumentException>(() => device.Submit([new Core.Color(1f, 1, 1, 1)]));
    }

    [TestMethod]
    public void CommitAppliesCorrectionsAndMarksTheOutput()
    {
        TestDevice device = TestDevice.CreateRow(2);
        device.ColorCorrections.Add(new HalfBrightness());
        device.Commit(false);
        device.TestQueue.Write();

        device.Leds[0].Color = new Core.Color(1f, 1, 1, 1);
        device.Commit(false);
        TestBatch batch = device.TestQueue.Write();

        Core.Color expected = Snap(new Core.Color(1, 0.5f, 0.5f, 0.5f));
        Assert.AreEqual(expected, device.Leds[0].Output);
        Assert.AreEqual(new Core.Color(1f, 1, 1, 1), device.Leds[0].Color);
        Assert.IsFalse(batch.IsFlush);
        CollectionAssert.AreEqual(new[] { (0, (int)LedId.Keyboard_Escape, expected) }, batch.Changed);
    }

    [TestMethod]
    public void CorrectionsGetOpaqueColors()
    {
        TestDevice device = TestDevice.CreateRow(3);
        RecordingCorrection correction = new();
        device.ColorCorrections.Add(correction);
        Core.Color nan = Core.Color.FromVector128Unclamped(System.Runtime.Intrinsics.Vector128.Create(float.NaN, 1, 1, 1));
        device.Submit([new Core.Color(0.5f, 1, 0.5f, 0), Core.Color.Transparent, nan]);

        device.Commit(false);
        device.Commit(false, false);

        CollectionAssert.AreEqual(new[] { new Core.Color(1, 0.5f, 0.25f, 0), BLACK, BLACK }, correction.Calls[0]);
        CollectionAssert.AreEqual(new[] { new Core.Color(1, 1, 0.5f, 0), Core.Color.Transparent, Core.Color.Transparent }, correction.Calls[1]);
    }

    [TestMethod]
    public void OverTransparentCorrectedLedsThatAreNotDrivenAreNotSent()
    {
        TestDevice device = TestDevice.CreateRow(2);
        device.ColorCorrections.Add(new HalfBrightness());
        device.Leds[0].Color = new Core.Color(0.5f, 1, 1, 1);

        device.Commit(false, false);
        TestBatch batch = device.TestQueue.Write();

        Core.Color expected = Snap(new Core.Color(1, 0.5f, 0.5f, 0.5f));
        CollectionAssert.AreEqual(new[] { (0, (int)LedId.Keyboard_Escape, expected) }, batch.Changed);
        CollectionAssert.AreEqual(new[] { expected, BLACK }, device.Leds.Select(x => x.Output).ToArray());
    }

    [TestMethod]
    public void FirstCommitAfterConfigureLedsIsAFlush()
    {
        TestDevice device = TestDevice.CreateRow(2);

        device.Commit(false);
        Assert.IsTrue(device.TestQueue.Write().IsFlush);

        device.Leds[0].Color = new Core.Color(1f, 1, 0, 0);
        device.Commit(false);
        Assert.IsFalse(device.TestQueue.Write().IsFlush);

        device.ConfigureLeds(leds => leds.Add(LedId.Keyboard_A, new Point(), new Size(1)));
        device.Commit(false);
        TestBatch batch = device.TestQueue.Write();
        Assert.IsTrue(batch.IsFlush);
        Assert.HasCount(3, batch.Changed);
    }

    [TestMethod]
    public void UnchangedOutputIsNotMarked()
    {
        TestDevice device = TestDevice.CreateRow(2);
        device.Leds[0].Color = new Core.Color(1f, 1, 0, 0);
        device.Commit(false);
        device.TestQueue.Write();

        device.Commit(false);
        Assert.IsFalse(device.TestQueue.HasPendingUpdate);

        // The same byte value after quantization
        device.Leds[0].Color = new Core.Color(1, 0.999f, 0, 0);
        device.Commit(false);
        Assert.IsFalse(device.TestQueue.HasPendingUpdate);
        Assert.IsNull(device.TestQueue.Write());
    }

    [TestMethod]
    public void OnlyChangedSlotsAreMarked()
    {
        // Long enough for a second bitset word
        TestDevice device = TestDevice.CreateRow(70);
        device.Commit(false);
        device.TestQueue.Write();

        int[] changed = [0, 3, 9, 31, 63, 64, 66, 69];
        foreach (int slot in changed)
            device.Leds[slot].Color = new Core.Color(1, 0, 0, (slot + 1) / 100f);
        device.Commit(false);
        TestBatch batch = device.TestQueue.Write();

        Assert.IsFalse(batch.IsFlush);
        CollectionAssert.AreEqual(changed, batch.Changed.Select(x => x.Slot).ToArray());
        foreach (int slot in changed)
            Assert.AreEqual(Snap(new Core.Color(1, 0, 0, (slot + 1) / 100f)), device.Leds[slot].Output);
    }

    [TestMethod]
    public void ColorsAreRoundedToTheResolutionOfTheQueue()
    {
        foreach (int resolution in new[] { 255, 100, 65535 })
        {
            TestDevice device = TestDevice.CreateRow(2, colorResolution: resolution);
            device.Leds[0].Color = new Core.Color(1, 0.5f, 0.25f, 0.123456f);
            device.Commit(false);
            TestBatch batch = device.TestQueue.Write();

            Core.Color output = batch.Colors[0];
            Assert.AreEqual(Snap(new Core.Color(1, 0.5f, 0.25f, 0.123456f), resolution), output);
            foreach (float component in new[] { output.A, output.R, output.G, output.B })
                Assert.AreEqual(MathF.Round(component * resolution), component * resolution, 0.01f, $"resolution {resolution}");
        }
    }

    [TestMethod]
    public void ChangesBelowTheResolutionAreNotSent()
    {
        TestDevice device8 = TestDevice.CreateRow(1);
        TestDevice device16 = TestDevice.CreateRow(1, colorResolution: 65535);
        foreach (TestDevice device in new[] { device8, device16 })
        {
            device.Leds[0].Color = new Core.Color(1, 0.5f, 0, 0);
            device.Commit(false);
            device.TestQueue.Write();

            // Less than an 8 bit step
            device.Leds[0].Color = new Core.Color(1, 0.501f, 0, 0);
            device.Commit(false);
        }

        Assert.IsNull(device8.TestQueue.Write());
        Assert.AreEqual(Snap(new Core.Color(1, 0.501f, 0, 0), 65535), device16.TestQueue.Write().Changed.Single().Color);
    }

    [TestMethod]
    public void QueueRejectsInvalidResolutions()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TestDevice.CreateRow(1, colorResolution: 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TestDevice.CreateRow(1, colorResolution: 65536));
    }

    [TestMethod]
    public void TransparentSlotsTurnTheLedsOff()
    {
        TestDevice device = TestDevice.CreateRow(20);
        device.Leds[1].Color = new Core.Color(1f, 1, 0, 0);
        device.Leds[17].Color = new Core.Color(1f, 1, 0, 0);
        device.Commit(false);
        device.TestQueue.Write();

        device.Leds[1].Color = new Core.Color(0f, 0, 1, 0);
        device.Leds[17].Color = new Core.Color(0.001f, 0, 1, 0);
        device.Leds[2].Color = new Core.Color(0f, 1, 1, 1);
        device.Commit(false);

        // The third one was off already
        CollectionAssert.AreEqual(new[] { (1, BLACK), (17, BLACK) }, device.TestQueue.Write().Changed.Select(x => (x.Slot, x.Color)).ToArray());
        Assert.AreEqual(BLACK, device.Leds[1].Output);
        Assert.AreEqual(BLACK, device.Leds[17].Output);
        Assert.AreEqual(BLACK, device.Leds[2].Output);
    }

    [TestMethod]
    public void UndrivenLedsAreOpaqueBlack()
    {
        TestDevice device = TestDevice.CreateRow(2);

        // A heartbeat before the first commit
        Assert.AreEqual(UpdateResult.Ok, device.TestQueue.Process(true));
        CollectionAssert.AreEqual(new[] { BLACK, BLACK }, device.TestQueue.Batches.Single().Colors);

        device.Leds[1].Color = new Core.Color(0.5f, 1, 0, 0);
        device.Commit(false);
        TestBatch batch = device.TestQueue.Write();

        Assert.IsTrue(batch.IsFlush);
        CollectionAssert.AreEqual(new[] { BLACK, Core.Color.FromRgb(128, 0, 0) }, batch.Colors);
        Assert.AreEqual(BLACK, device.Leds[0].Output);

        device.ConfigureLeds(leds => leds.Add(LedId.Keyboard_A, new Point(), new Size(1)));
        Assert.AreEqual(Core.Color.FromRgb(128, 0, 0), device.Leds[1].Output);
        Assert.AreEqual(BLACK, device.Leds[2].Output);
    }

    [TestMethod]
    public void FrameCommittedIsRaisedAfterEachCommit()
    {
        TestDevice device = TestDevice.CreateRow(3);
        List<(IRGBDevice Device, LedCollection Leds, bool IsFlush, int ChangedCount, Core.Color[] Output)> events = [];
        device.FrameCommitted += (sender, args) =>
        {
            Assert.AreSame(device, sender);
            events.Add((args.Device, args.Leds, args.IsFlush, args.ChangedCount, args.Output.ToArray()));
        };

        device.Leds[1].Color = new Core.Color(1f, 0, 0, 1);
        device.Commit(false);
        device.Commit(false);

        Assert.HasCount(2, events);
        Assert.AreSame(device, events[0].Device);
        Assert.AreSame(device.Leds, events[0].Leds);

        Assert.IsTrue(events[0].IsFlush);
        Assert.AreEqual(1, events[0].ChangedCount);
        CollectionAssert.AreEqual(new[] { BLACK, new Core.Color(1f, 0, 0, 1), BLACK }, events[0].Output);

        Assert.IsFalse(events[1].IsFlush);
        Assert.AreEqual(0, events[1].ChangedCount);
    }

    [TestMethod]
    public void ResendSendsAllLedsWithoutACommit()
    {
        TestDevice device = TestDevice.CreateRow(2);
        Core.Color red = new(1f, 1, 0, 0);
        Core.Color blue = new(1f, 0, 0, 1);
        device.Submit([red, blue]);
        device.Commit(false);
        device.TestQueue.Write();
        Assert.IsNull(device.TestQueue.Write());

        device.TestQueue.Resend();

        TestBatch batch = device.TestQueue.Write();
        Assert.IsTrue(batch.IsFlush);
        CollectionAssert.AreEqual(new[] { (int)LedId.Keyboard_Escape, (int)LedId.Keyboard_Escape + 1 }, batch.Changed.Select(x => x.Key).ToArray());
        CollectionAssert.AreEqual(new[] { red, blue }, batch.Changed.Select(x => x.Color).ToArray());
    }

    [TestMethod]
    public void RequestFlushMakesTheNextCommitAFlush()
    {
        TestDevice device = TestDevice.CreateRow(2);
        device.Commit(false);
        device.TestQueue.Write();

        device.RequestFlush();
        device.Commit(false);

        Assert.IsTrue(device.TestQueue.Write().IsFlush);
    }

    [TestMethod]
    public void LedsWithoutKeyAreNeverSent()
    {
        TestDevice device = TestDevice.CreateRow(3, id => id != LedId.Keyboard_Escape + 1);

        device.Commit(false);
        TestBatch batch = device.TestQueue.Write();

        CollectionAssert.AreEqual(new[] { 0, 2 }, batch.Changed.Select(x => x.Slot).ToArray());
        CollectionAssert.AreEqual(new[] { (int)LedId.Keyboard_Escape, (int)LedId.Keyboard_Escape + 2 }, batch.Keys);
    }

    [TestMethod]
    public void MinUpdateIntervalIsPassedToTheQueue()
    {
        TestDevice device = TestDevice.CreateRow(1);

        device.MinUpdateInterval = TimeSpan.FromMilliseconds(50);

        Assert.AreEqual(TimeSpan.FromMilliseconds(50), device.TestQueue.MinUpdateInterval);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => device.MinUpdateInterval = TimeSpan.FromMilliseconds(-1));
    }

    [TestMethod]
    public void ConnectionStateLedsAndMetadataRaisePropertyChanged()
    {
        TestDevice device = TestDevice.CreateRow(1);
        List<string> properties = [];
        device.PropertyChanged += (_, args) => properties.Add(args.PropertyName);

        device.SetConnectionState(DeviceConnectionState.Disconnected, ConnectionChangeReason.Departed);
        device.ConfigureLeds(leds => leds.Add(LedId.Keyboard_B, new Point(10, 0), new Size(10, 10)));
        device.LayoutMetadata = "metadata";
        device.LayoutMetadata = "metadata";

        CollectionAssert.IsSubsetOf(new[] { nameof(IRGBDevice.ConnectionState), nameof(IRGBDevice.Leds), nameof(IRGBDevice.LayoutMetadata) }, properties);
        Assert.AreEqual(1, properties.Count(x => x == nameof(IRGBDevice.LayoutMetadata)));
    }

    [TestMethod]
    public void ConnectionChangedIsRaisedOnChange()
    {
        TestDevice device = TestDevice.CreateRow(1);
        List<DeviceConnectionChangedEventArgs> events = [];
        device.ConnectionChanged += (_, args) => events.Add(args);
        InvalidOperationException exception = new();

        Assert.AreEqual(DeviceConnectionState.Connected, device.ConnectionState);
        device.SetConnectionState(DeviceConnectionState.Disconnected, ConnectionChangeReason.WriteFailures, exception);
        device.SetConnectionState(DeviceConnectionState.Disconnected, ConnectionChangeReason.Departed);

        DeviceConnectionChangedEventArgs args = events.Single();
        Assert.AreEqual(DeviceConnectionState.Connected, args.OldState);
        Assert.AreEqual(DeviceConnectionState.Disconnected, args.NewState);
        Assert.AreEqual(ConnectionChangeReason.WriteFailures, args.Reason);
        Assert.AreSame(exception, args.Exception);
        Assert.AreEqual(DeviceConnectionState.Disconnected, device.ConnectionState);
    }

    [TestMethod]
    public void ConnectionChangesAreCountedInTheMetrics()
    {
        TestDevice device = TestDevice.CreateRow(1);
        using TestMeterListener listener = new();

        device.SetConnectionState(DeviceConnectionState.Disconnected, ConnectionChangeReason.WriteFailures);
        device.SetConnectionState(DeviceConnectionState.Disconnected, ConnectionChangeReason.Departed);
        device.SetConnectionState(DeviceConnectionState.Connected, ConnectionChangeReason.Rebound);

        TestMeterListener.Measurement[] changes = listener.OnThread("rgbnet.device.connection.changes");
        CollectionAssert.AreEqual(new[] { "WriteFailures", "Rebound" }, changes.Select(x => x.Tags["reason"]).ToArray());
        Assert.IsTrue(changes.All(x => (x.Value == 1) && Equals(x.Tags["provider"], "Test")));
    }

    [TestMethod]
    public void IdAndProvider()
    {
        TestDevice device = TestDevice.CreateRow(1, hardwareKey: "serial:42");

        Assert.AreEqual(new DeviceId("Test", "serial:42"), device.Id);
        Assert.AreEqual(device.Id.ToString(), device.TestQueue.Name);
        Assert.Contains((IRGBDevice)device, device.Provider.Devices);
    }

    #endregion
}
