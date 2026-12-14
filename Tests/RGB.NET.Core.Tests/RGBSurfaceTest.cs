using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Tests.TestDevices;

namespace RGB.NET.Core.Tests;

[TestClass]
public class RGBSurfaceTest
{
    #region Constants

    private static readonly TimeSpan TIMEOUT = TimeSpan.FromSeconds(10);
    private static readonly Core.Color RED = new(1f, 1, 0, 0);
    private static readonly Core.Color GREEN = new(1f, 0, 1, 0);

    #endregion

    #region Frame

    [TestMethod]
    public void UpdateCommitsAllAttachedDevices()
    {
        using RGBSurface surface = new();
        TestDevice device1 = TestDevice.CreateRow(2, hardwareKey: "1");
        TestDevice device2 = TestDevice.CreateRow(3, hardwareKey: "2");
        surface.Attach(device1);
        surface.Attach(device2);
        device1.Leds[1].Color = RED;

        surface.Update();

        Assert.AreEqual(RED, device1.Leds[1].Output);
        Assert.HasCount(2, device1.TestQueue.Write().Changed);
        Assert.HasCount(3, device2.TestQueue.Write().Changed);
    }

    [TestMethod]
    public void SkipCommitDoesntCommit()
    {
        using RGBSurface surface = new();
        TestDevice device = TestDevice.CreateRow(2);
        surface.Attach(device);
        device.Leds[0].Color = RED;

        surface.Update(UpdateFlags.SkipCommit);

        Assert.AreEqual(new Core.Color(1f, 0, 0, 0), device.Leds[0].Output);
        Assert.IsNull(device.TestQueue.Write());
    }

    [TestMethod]
    public void FlushLedsSendsUnchangedLeds()
    {
        using RGBSurface surface = new();
        TestDevice device = TestDevice.CreateRow(3);
        surface.Attach(device);
        surface.Update();
        device.TestQueue.Write();

        surface.Update();
        Assert.IsNull(device.TestQueue.Write());

        surface.Update(UpdateFlags.FlushLeds);
        Assert.HasCount(3, device.TestQueue.Write().Changed);
    }

    [TestMethod]
    public void RenderersRunInOrderAndTheirColorsAreCommitted()
    {
        using RGBSurface surface = new();
        TestDevice device = TestDevice.CreateRow(2);
        surface.Attach(device);
        List<string> calls = [];
        TestRenderer late = new(1, (in FrameContext _) => calls.Add("late"));
        TestRenderer first = new(0, (in FrameContext context) =>
        {
            calls.Add("first");
            context.GetColors(device)[0] = RED;
        });
        TestRenderer second = new(0, (in FrameContext context) =>
        {
            calls.Add("second");
            context.GetColors(device)[1] = GREEN;
        });
        surface.AddRenderer(late);
        surface.AddRenderer(first);
        surface.AddRenderer(second);

        surface.Update();

        CollectionAssert.AreEqual(new[] { "first", "second", "late" }, calls);
        CollectionAssert.AreEqual(new ISurfaceRenderer[] { first, second, late }, surface.Renderers.ToArray());
        Assert.AreEqual(RED, device.Leds[0].Output);
        Assert.AreEqual(GREEN, device.Leds[1].Output);
    }

    [TestMethod]
    public void RendererSeesTheFrame()
    {
        using RGBSurface surface = new();
        TestDevice device = TestDevice.CreateRow(2);
        surface.Attach(device);
        (RGBSurface surface, UpdateFlags flags, int devices, long frame) seen = default;
        surface.AddRenderer(new TestRenderer(0, (in FrameContext context) => seen = (context.Surface, context.Flags, context.Devices.Length, context.Time.FrameNumber)));

        surface.Update(UpdateFlags.FlushLeds);

        Assert.AreEqual((surface, UpdateFlags.FlushLeds, 1, 1L), seen);
    }

    [TestMethod]
    public void ColorsCanBeTakenTogetherWithTheirLeds()
    {
        using RGBSurface surface = new();
        TestDevice device = TestDevice.CreateRow(2);
        surface.Attach(device);
        LedCollection seen = null;
        surface.AddRenderer(new TestRenderer(0, (in FrameContext context) =>
        {
            Span<Core.Color> colors = context.GetColors(device, out seen);
            colors[seen[LedId.Keyboard_Escape + 1].Index] = GREEN;
        }));

        surface.Update();

        Assert.AreSame(device.Leds, seen);
        Assert.AreEqual(GREEN, device.Leds[1].Output);
    }

    [TestMethod]
    public void SkipRenderSkipsTheRenderers()
    {
        using RGBSurface surface = new();
        TestDevice device = TestDevice.CreateRow(1);
        surface.Attach(device);
        device.Leds[0].Color = RED;
        surface.AddRenderer(new TestRenderer(0, (in FrameContext context) => context.GetColors(device)[0] = GREEN));

        surface.Update(UpdateFlags.SkipRender);

        Assert.AreEqual(RED, device.Leds[0].Output);
    }

    [TestMethod]
    public void ColorsAreClearedAfterTheCommitByDefault()
    {
        Assert.IsTrue(new SurfaceOptions().ClearAfterCommit);

        using RGBSurface surface = new();
        TestDevice device = TestDevice.CreateRow(2);
        surface.Attach(device);
        Core.Color seen = default;
        surface.AddRenderer(new TestRenderer(0, (in FrameContext context) =>
                                                {
                                                    Span<Core.Color> colors = context.GetColors(device);
                                                    seen = colors[0];
                                                    colors[1] = RED;
                                                }));

        // Set between frames, the frame uses it
        device.Leds[0].Color = RED;
        surface.Update();
        Assert.AreEqual(RED, seen);
        Assert.AreEqual(RED, device.Leds[1].Output);

        surface.Update();
        Assert.AreEqual(Core.Color.Transparent, seen);
        Assert.AreEqual(Core.Color.Transparent, device.Leds[1].Color);
    }

    [TestMethod]
    public void ColorsAreKeptWithoutCommit()
    {
        using RGBSurface surface = new();
        TestDevice device = TestDevice.CreateRow(1);
        surface.Attach(device);
        surface.AddRenderer(new TestRenderer(0, (in FrameContext context) => context.GetColors(device)[0] = RED));

        surface.Update(UpdateFlags.SkipCommit);
        Assert.AreEqual(RED, device.Leds[0].Color);

        // The next frame commits them
        surface.Update(UpdateFlags.SkipRender);
        Assert.AreEqual(RED, device.Leds[0].Output);
        Assert.AreEqual(Core.Color.Transparent, device.Leds[0].Color);
    }

    [TestMethod]
    public void ColorsAreKeptWithoutClearAfterCommit()
    {
        using RGBSurface surface = new(new SurfaceOptions { ClearAfterCommit = false });
        TestDevice device = TestDevice.CreateRow(1);
        surface.Attach(device);
        device.Leds[0].Color = RED;

        surface.Update();
        surface.Update();

        Assert.AreEqual(RED, device.Leds[0].Color);
        Assert.AreEqual(RED, device.Leds[0].Output);
    }

    [TestMethod]
    public void OverTransparentClearedLedsKeepTheirLastColor()
    {
        Assert.IsTrue(new SurfaceOptions().CompositeOverBlack);

        using RGBSurface surface = new(new SurfaceOptions { CompositeOverBlack = false });
        TestDevice device = TestDevice.CreateRow(2);
        surface.Attach(device);
        device.Leds[0].Color = new Core.Color(0.5f, 1, 0, 0);

        surface.Update();
        Assert.AreEqual(RED, device.Leds[0].Output);
        CollectionAssert.AreEqual(new[] { (0, (int)LedId.Keyboard_Escape, RED) }, device.TestQueue.Write().Changed);

        // Cleared to transparent, nothing drives it anymore
        surface.Update();
        Assert.AreEqual(RED, device.Leds[0].Output);
        Assert.IsNull(device.TestQueue.Write());
    }

    [TestMethod]
    public void ColorsSubmittedInUpdatedAreUsedByTheNextFrame()
    {
        using RGBSurface surface = new();
        TestDevice device = TestDevice.CreateRow(2);
        surface.Attach(device);
        Core.Color[] seen = new Core.Color[2];
        device.FrameCommitted += (_, args) => args.Output.CopyTo(seen);
        surface.Updated += (_, args) =>
        {
            if (args.Time.FrameNumber == 1)
                device.Submit([RED, GREEN]);
        };

        surface.Update();
        Assert.AreEqual(RED, device.Leds[0].Color);

        surface.Update();
        CollectionAssert.AreEqual(new[] { RED, GREEN }, seen);
        Assert.AreEqual(Core.Color.Transparent, device.Leds[0].Color);
    }

    [TestMethod]
    public void EveryDeviceIsClearedRightAfterItsCommit()
    {
        using RGBSurface surface = new();
        TestDevice device1 = TestDevice.CreateRow(1, hardwareKey: "1");
        TestDevice device2 = TestDevice.CreateRow(1, hardwareKey: "2");
        surface.Attach(device1);
        surface.Attach(device2);
        List<(Core.Color, Core.Color)> seen = [];
        device2.FrameCommitted += (_, _) => seen.Add((device1.Leds[0].Color, device2.Leds[0].Color));
        device1.Leds[0].Color = RED;
        device2.Leds[0].Color = GREEN;

        surface.Update();

        // The first device is cleared already, the second one only after its handlers
        CollectionAssert.AreEqual(new[] { (Core.Color.Transparent, GREEN) }, seen);
        Assert.AreEqual(Core.Color.Transparent, device2.Leds[0].Color);
    }

    [TestMethod]
    public void FailingRendererIsLoggedThrottledAndTheFrameContinues()
    {
        FakeTimeProvider time = new();
        TestLogger logger = new();
        using RGBSurface surface = new(new SurfaceOptions { TimeProvider = time }, logger);
        TestDevice device = TestDevice.CreateRow(1);
        surface.Attach(device);
        surface.AddRenderer(new TestRenderer(0, (in FrameContext _) => throw new InvalidOperationException("Test")));
        surface.AddRenderer(new TestRenderer(1, (in FrameContext context) => context.GetColors(device)[0] = RED));

        surface.Update();
        surface.Update();
        time.Advance(TimeSpan.FromSeconds(9));
        surface.Update();

        Assert.AreEqual(RED, device.Leds[0].Output);
        Assert.AreEqual(1, logger.Count(1000));

        time.Advance(TimeSpan.FromSeconds(1));
        surface.Update();

        Assert.AreEqual(2, logger.Count(1000));
    }

    [TestMethod]
    public void RendererFailedIsRaisedForEveryFailure()
    {
        TestLogger logger = new();
        using RGBSurface surface = new(new SurfaceOptions { TimeProvider = new FakeTimeProvider() }, logger);
        InvalidOperationException failure = new("Test");
        TestRenderer failing = new(0, (in FrameContext _) => throw failure);
        surface.AddRenderer(failing);
        List<RendererFailedEventArgs> failures = [];
        surface.RendererFailed += (_, _) => throw new InvalidOperationException("Handler");
        surface.RendererFailed += (_, args) => failures.Add(args);

        surface.Update();
        surface.Update();

        Assert.HasCount(2, failures);
        Assert.IsTrue(failures.All(x => (x.Renderer == failing) && (x.Exception == failure)));
        Assert.AreEqual(1, logger.Count(1000));
        Assert.AreEqual(1, logger.Count(1002));
    }

    [TestMethod]
    public void FrameDurationIsRecordedForEveryFrame()
    {
        FakeTimeProvider time = new();
        using RGBSurface surface = new(new SurfaceOptions { TimeProvider = time });
        surface.AddRenderer(new TestRenderer(0, (in FrameContext _) => time.Advance(TimeSpan.FromMilliseconds(3))));
        using TestMeterListener listener = new();

        surface.Update();
        surface.Update(UpdateFlags.SkipRender);

        CollectionAssert.AreEqual(new[] { 0.003, 0.0 }, listener.OnThread("rgbnet.frame.duration").Select(x => x.Value).ToArray());
    }

    [TestMethod]
    public void RenderDurationIsRecordedPerRendererWithItsTypeName()
    {
        FakeTimeProvider time = new();
        using RGBSurface surface = new(new SurfaceOptions { TimeProvider = time });
        surface.AddRenderer(new TestRenderer(0, (in FrameContext _) => time.Advance(TimeSpan.FromMilliseconds(2))));
        surface.AddRenderer(new TestRenderer(1, (in FrameContext _) =>
        {
            time.Advance(TimeSpan.FromMilliseconds(5));
            throw new InvalidOperationException("Test");
        }));
        using TestMeterListener listener = new();

        surface.Update();

        TestMeterListener.Measurement[] measurements = listener.OnThread("rgbnet.render.duration");
        CollectionAssert.AreEqual(new[] { 0.002, 0.005 }, measurements.Select(x => x.Value).ToArray());
        Assert.IsTrue(measurements.All(x => Equals(x.Tags["renderer"], nameof(TestRenderer))));
    }

    [TestMethod]
    public void RendererFailuresAreCountedWhileTheLogIsThrottled()
    {
        TestLogger logger = new();
        using RGBSurface surface = new(new SurfaceOptions { TimeProvider = new FakeTimeProvider() }, logger);
        surface.AddRenderer(new TestRenderer(0, (in FrameContext _) => throw new InvalidOperationException("Test")));
        using TestMeterListener listener = new();

        surface.Update();
        surface.Update();
        surface.Update();

        TestMeterListener.Measurement[] failures = listener.OnThread("rgbnet.render.failures");
        Assert.AreEqual(3, failures.Sum(x => x.Value));
        Assert.IsTrue(failures.All(x => Equals(x.Tags["renderer"], nameof(TestRenderer))));
        Assert.AreEqual(1, logger.Count(1000));
    }

    [TestMethod]
    public void FailingFrameHandlerIsLoggedAndTheFrameContinues()
    {
        TestLogger logger = new();
        using RGBSurface surface = new(null, logger);
        TestDevice device = TestDevice.CreateRow(1);
        surface.Attach(device);
        device.Leds[0].Color = RED;
        List<string> calls = [];
        surface.Updating += (_, _) => throw new InvalidOperationException("Test");
        surface.Updating += (_, _) => calls.Add("updating");
        surface.Updated += (_, _) => throw new InvalidOperationException("Test");
        surface.Updated += (_, _) => calls.Add("updated");

        surface.Update();

        Assert.AreEqual(RED, device.Leds[0].Output);
        CollectionAssert.AreEqual(new[] { "updating", "updated" }, calls);
        Assert.AreEqual(2, logger.Count(1002));
    }

    [TestMethod]
    public void FailingFrameCommittedHandlerIsLoggedAndTheFrameContinues()
    {
        TestLogger logger = new();
        using RGBSurface surface = new(null, logger);
        TestDevice device1 = TestDevice.CreateRow(1, hardwareKey: "1");
        TestDevice device2 = TestDevice.CreateRow(1, hardwareKey: "2");
        surface.Attach(device1);
        surface.Attach(device2);
        List<string> calls = [];
        device1.FrameCommitted += (_, _) => throw new InvalidOperationException("Test");
        device1.FrameCommitted += (_, _) => calls.Add("1");
        device2.FrameCommitted += (_, _) => calls.Add("2");
        device1.Leds[0].Color = RED;

        surface.Update();

        CollectionAssert.AreEqual(new[] { "1", "2" }, calls);
        Assert.AreEqual(Core.Color.Transparent, device1.Leds[0].Color);
        Assert.AreEqual(1, logger.Count(1002));
        Assert.AreEqual(0, logger.Count(1001));
    }

    [TestMethod]
    public void FrameTimeIsMeasuredFromTheFirstFrame()
    {
        FakeTimeProvider time = new();
        using RGBSurface surface = new(new SurfaceOptions { TimeProvider = time });
        List<FrameTime> frames = [];
        surface.Updating += (_, args) => frames.Add(args.Time);

        time.Advance(TimeSpan.FromSeconds(5));
        surface.Update();
        time.Advance(TimeSpan.FromMilliseconds(16));
        surface.Update();
        time.Advance(TimeSpan.FromMilliseconds(10));
        surface.Update();

        CollectionAssert.AreEqual(new[]
        {
            new FrameTime(1, TimeSpan.Zero, TimeSpan.Zero),
            new FrameTime(2, TimeSpan.FromMilliseconds(16), TimeSpan.FromMilliseconds(16)),
            new FrameTime(3, TimeSpan.FromMilliseconds(10), TimeSpan.FromMilliseconds(26))
        }, frames);
    }

    [TestMethod]
    public void FrameArgsCanBeKept()
    {
        using RGBSurface surface = new();
        List<SurfaceUpdateEventArgs> updating = [];
        List<SurfaceUpdateEventArgs> updated = [];
        surface.Updating += (_, e) => updating.Add(e);
        surface.Updated += (_, e) => updated.Add(e);

        surface.Update(UpdateFlags.FlushLeds);
        surface.Update();

        CollectionAssert.AreEqual(new (IUpdateTrigger, UpdateFlags, long)[] { (null, UpdateFlags.FlushLeds, 1), (null, UpdateFlags.None, 2) },
                                  updating.Select(x => (x.Trigger, x.Flags, x.Time.FrameNumber)).ToArray());
        CollectionAssert.AreEqual(updating, updated);
    }

    [TestMethod]
    public void UpdateAfterDisposeThrows()
    {
        RGBSurface surface = new();
        surface.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => surface.Update());
    }

    #endregion

    #region Renderers

    [TestMethod]
    public void GetOrAddRendererCreatesOnlyOnce()
    {
        using RGBSurface surface = new();
        int created = 0;

        TestRenderer renderer1 = surface.GetOrAddRenderer(s =>
        {
            created++;
            Assert.AreSame(surface, s);
            return new TestRenderer(0, (in FrameContext _) => { });
        });
        TestRenderer renderer2 = surface.GetOrAddRenderer(_ => new TestRenderer(0, (in FrameContext _) => { }));

        Assert.AreSame(renderer1, renderer2);
        Assert.AreEqual(1, created);
        Assert.HasCount(1, surface.Renderers);
    }

    [TestMethod]
    public void AddAndRemoveRenderer()
    {
        using RGBSurface surface = new();
        TestRenderer renderer = new(0, (in FrameContext _) => { });

        surface.AddRenderer(renderer);
        surface.AddRenderer(renderer);
        Assert.HasCount(1, surface.Renderers);

        Assert.IsTrue(surface.RemoveRenderer(renderer));
        Assert.IsFalse(surface.RemoveRenderer(renderer));
        Assert.IsEmpty(surface.Renderers);
    }

    #endregion

    #region Triggers

    [TestMethod]
    public void AddedTriggerIsStartedAndRequestsFrames()
    {
        using RGBSurface surface = new();
        TestDevice device = TestDevice.CreateRow(2);
        surface.Attach(device);
        using ManualUpdateTrigger trigger = new();
        using BlockingCollection<(IUpdateTrigger trigger, UpdateFlags flags)> updates = [];
        surface.Updating += (_, args) => updates.Add((args.Trigger, args.Flags));

        surface.AddUpdateTrigger(trigger);
        Assert.IsTrue(trigger.IsRunning);

        UpdateFlags custom = (UpdateFlags)(1 << 16);
        trigger.Request(UpdateFlags.SkipCommit | custom);

        Assert.IsTrue(updates.TryTake(out (IUpdateTrigger trigger, UpdateFlags flags) update, TIMEOUT));
        Assert.AreSame(trigger, update.trigger);
        Assert.AreEqual(UpdateFlags.SkipCommit | custom, update.flags);
    }

    [TestMethod]
    public async Task ForeignTriggersAreNotStoppedByTheSurface()
    {
        await using ManualUpdateTrigger trigger = new();
        RGBSurface surface = new();
        surface.AddUpdateTrigger(trigger);
        surface.AddUpdateTrigger(trigger);
        Assert.HasCount(1, surface.UpdateTriggers);

        Assert.IsTrue(surface.RemoveUpdateTrigger(trigger));
        Assert.IsFalse(surface.RemoveUpdateTrigger(trigger));
        Assert.IsTrue(trigger.IsRunning);

        surface.AddUpdateTrigger(trigger);
        await surface.DisposeAsync();

        Assert.IsTrue(trigger.IsRunning);
        Assert.IsEmpty(surface.UpdateTriggers);
    }

    [TestMethod]
    public async Task StartUpdatingCreatesOneOwnedTimer()
    {
        RGBSurface surface = new(new SurfaceOptions { TimeProvider = new FakeTimeProvider() });

        TimerUpdateTrigger trigger = surface.StartUpdating(30);
        Assert.IsTrue(trigger.IsRunning);

        Assert.AreSame(trigger, surface.StartUpdating(50));
        Assert.AreEqual(TimeSpan.FromMilliseconds(20), trigger.Interval);
        Assert.HasCount(1, surface.UpdateTriggers);

        await surface.DisposeAsync();

        Assert.IsFalse(trigger.IsRunning);
        Assert.ThrowsExactly<ObjectDisposedException>(trigger.Start);
    }

    [TestMethod]
    public void RemovingTheOwnedTimerDisposesIt()
    {
        using RGBSurface surface = new(new SurfaceOptions { TimeProvider = new FakeTimeProvider() });
        TimerUpdateTrigger trigger = surface.StartUpdating();

        Assert.IsTrue(surface.RemoveUpdateTrigger(trigger));

        Assert.IsFalse(trigger.IsRunning);
        Assert.ThrowsExactly<ObjectDisposedException>(trigger.Start);
        Assert.AreNotSame(trigger, surface.StartUpdating());
    }

    [TestMethod]
    public void ADisposedOwnedTimerIsReplaced()
    {
        using RGBSurface surface = new(new SurfaceOptions { TimeProvider = new FakeTimeProvider() });
        TimerUpdateTrigger trigger = surface.StartUpdating();

        trigger.Dispose();
        TimerUpdateTrigger replacement = surface.StartUpdating();

        Assert.AreNotSame(trigger, replacement);
        Assert.IsTrue(replacement.IsRunning);
        CollectionAssert.AreEqual(new IUpdateTrigger[] { replacement }, surface.UpdateTriggers.ToArray());
    }

    #endregion

    #region Devices & Layout

    [TestMethod]
    public void AttachAndDetachRaiseEvents()
    {
        using RGBSurface surface = new();
        TestDevice device = TestDevice.CreateRow(2);
        List<DevicesChangedEventArgs> devicesChanged = [];
        List<long> layoutChanged = [];
        surface.DevicesChanged += (_, args) => devicesChanged.Add(args);
        surface.LayoutChanged += (_, args) => layoutChanged.Add(args.LayoutVersion);

        surface.Attach(device);
        Assert.AreSame(surface, device.Surface);
        Assert.IsTrue(surface.Detach(device));
        Assert.IsNull(device.Surface);
        Assert.IsFalse(surface.Detach(device));

        Assert.HasCount(2, devicesChanged);
        CollectionAssert.AreEqual(new IRGBDevice[] { device }, devicesChanged[0].Added.ToArray());
        Assert.IsEmpty(devicesChanged[0].Removed);
        Assert.IsEmpty(devicesChanged[1].Added);
        CollectionAssert.AreEqual(new IRGBDevice[] { device }, devicesChanged[1].Removed.ToArray());
        CollectionAssert.AreEqual(new[] { 1L, 2L }, layoutChanged);
        Assert.IsEmpty(surface.Devices);
    }

    [TestMethod]
    public void SurfaceChangesAreNotifiedOutsideOfTheLocks()
    {
        using RGBSurface surface = new();
        TestDevice device = TestDevice.CreateRow(1);
        List<string> events = [];
        bool canOtherThreadAttach = false;
        device.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(IRGBDevice.Surface)) return;

            events.Add(device.Surface == null ? "detached" : "attached");
            canOtherThreadAttach = Task.Run(() => surface.Attach(TestDevice.CreateRow(1, hardwareKey: $"other{events.Count}"))).Wait(TIMEOUT);
        };
        surface.DevicesChanged += (_, args) =>
        {
            if (args.Added.Contains(device) || args.Removed.Contains(device))
                events.Add("devices");
        };

        surface.Attach(device);
        Assert.IsTrue(canOtherThreadAttach);
        surface.Detach(device);

        CollectionAssert.AreEqual(new[] { "attached", "devices", "detached", "devices" }, events);
        Assert.IsTrue(canOtherThreadAttach);
    }

    [TestMethod]
    public void DeviceCanOnlyBeAttachedOnce()
    {
        using RGBSurface surface = new();
        using RGBSurface other = new();
        TestDevice device = TestDevice.CreateRow(1);
        surface.Attach(device);

        Assert.ThrowsExactly<InvalidOperationException>(() => surface.Attach(device));
        Assert.ThrowsExactly<InvalidOperationException>(() => other.Attach(device));
        Assert.HasCount(1, surface.Devices);
    }

    [TestMethod]
    public void LayoutVersionIncreasesOnLayoutChanges()
    {
        using RGBSurface surface = new();
        TestDevice device = TestDevice.CreateRow(2);
        surface.Attach(device);
        List<long> layoutChanged = [];
        surface.LayoutChanged += (_, args) => layoutChanged.Add(args.LayoutVersion);

        long version = surface.LayoutVersion;
        device.Location = new Point(5, 5);
        Assert.IsGreaterThan(version, surface.LayoutVersion);
        Assert.HasCount(1, layoutChanged);

        version = surface.LayoutVersion;
        device.ConfigureLeds(leds => leds.Place(leds[LedId.Keyboard_Escape]!, new Point(2, 2), new Size(10, 10)));
        Assert.IsGreaterThan(version, surface.LayoutVersion);
        Assert.HasCount(2, layoutChanged);

        version = surface.LayoutVersion;
        device.ConfigureLeds(leds => leds.Add(LedId.Keyboard_A, new Point(20, 0), new Size(10, 10)));
        Assert.IsGreaterThan(version, surface.LayoutVersion);
        Assert.HasCount(3, layoutChanged);

        device.ConfigureLeds(leds => leds.Remove(LedId.Keyboard_A));
        Assert.HasCount(4, layoutChanged);
        Assert.AreEqual(surface.LayoutVersion, layoutChanged[^1]);
    }

    [TestMethod]
    public void DetachedDeviceDoesntChangeTheLayoutVersion()
    {
        using RGBSurface surface = new();
        TestDevice device = TestDevice.CreateRow(2);
        surface.Attach(device);
        surface.Detach(device);
        long version = surface.LayoutVersion;

        device.Location = new Point(5, 5);

        Assert.AreEqual(version, surface.LayoutVersion);
    }

    [TestMethod]
    public void BoundaryContainsAllDevicesAndFollowsChanges()
    {
        using RGBSurface surface = new();
        Assert.AreEqual(new Rectangle(), surface.Boundary);

        TestDevice device1 = TestDevice.CreateRow(2, hardwareKey: "1");
        TestDevice device2 = TestDevice.CreateRow(3, hardwareKey: "2");
        device2.Location = new Point(100, 50);
        surface.Attach(device1);
        surface.Attach(device2);

        Assert.AreEqual(new Rectangle(0, 0, 130, 60), surface.Boundary);

        device2.Location = new Point(200, 0);

        Assert.AreEqual(new Rectangle(0, 0, 230, 10), surface.Boundary);
    }

    [TestMethod]
    public void LedsContainsTheLedsOfAllDevices()
    {
        using RGBSurface surface = new();
        Assert.AreEqual(0, surface.Leds.Count);
        Assert.IsEmpty(surface.Leds);

        TestDevice device1 = TestDevice.CreateRow(2, hardwareKey: "1");
        TestDevice empty = TestDevice.Create(_ => { }, hardwareKey: "empty");
        TestDevice device2 = TestDevice.CreateRow(3, hardwareKey: "2");
        surface.Attach(device1);
        surface.Attach(empty);
        surface.Attach(device2);

        List<Led> leds = [];
        foreach (Led led in surface.Leds)
            leds.Add(led);

        Led[] expected = [.. device1.Leds, .. device2.Leds];
        CollectionAssert.AreEqual(expected, leds);
        CollectionAssert.AreEqual(expected, surface.Leds.ToArray());
        Assert.AreEqual(5, surface.Leds.Count);
    }

    [TestMethod]
    public void DisposeDetachesAllDevices()
    {
        RGBSurface surface = new();
        TestDevice device = TestDevice.CreateRow(1);
        surface.Attach(device);

        surface.Dispose();
        surface.Dispose();

        Assert.IsNull(device.Surface);
        Assert.IsEmpty(surface.Devices);
        Assert.ThrowsExactly<ObjectDisposedException>(() => surface.Attach(device));
    }

    #endregion

    #region Structural Events

    [TestMethod]
    public void StructuralEventsArePostedToTheEventContext()
    {
        QueueSynchronizationContext context = new();
        using RGBSurface surface = new(new SurfaceOptions { EventContext = context });
        TestDevice device = TestDevice.CreateRow(1);
        List<string> events = [];
        surface.DevicesChanged += (_, _) => events.Add("devices");
        surface.LayoutChanged += (_, _) => events.Add("layout");
        surface.Updating += (_, _) => events.Add("updating");

        surface.Attach(device);
        Assert.IsEmpty(events);

        surface.Update();
        CollectionAssert.AreEqual(new[] { "updating" }, events);

        context.RunAll();
        CollectionAssert.AreEqual(new[] { "updating", "devices", "layout" }, events);
    }

    [TestMethod]
    public void FailingStructuralHandlerIsLoggedAndTheOthersAreCalled()
    {
        TestLogger logger = new();
        using RGBSurface surface = new(null, logger);
        bool isCalled = false;
        surface.DevicesChanged += (_, _) => throw new InvalidOperationException("Test");
        surface.DevicesChanged += (_, _) => isCalled = true;

        surface.Attach(TestDevice.CreateRow(1));

        Assert.IsTrue(isCalled);
        Assert.AreEqual(1, logger.Count(1003));
    }

    [TestMethod]
    public void LayoutChangesInsideAFrameAreRaisedAfterIt()
    {
        using RGBSurface surface = new();
        TestDevice device = TestDevice.CreateRow(1);
        surface.Attach(device);
        List<string> events = [];
        bool canOtherThreadUpdate = false;
        surface.AddRenderer(new TestRenderer(0, (in FrameContext _) => device.Location += new Point(1, 0)));
        surface.Updated += (_, _) => events.Add("updated");
        surface.LayoutChanged += (_, _) =>
        {
            events.Add("layout");
            canOtherThreadUpdate = Task.Run(() => surface.Update(UpdateFlags.SkipRender)).Wait(TIMEOUT);
        };

        surface.Update();

        CollectionAssert.AreEqual(new[] { "updated", "layout", "updated" }, events);
        Assert.IsTrue(canOtherThreadUpdate);
    }

    [TestMethod]
    public void UpdateInsideAFrameThrows()
    {
        using RGBSurface surface = new();
        TestDevice device = TestDevice.CreateRow(1);
        surface.Attach(device);
        Exception fromHandler = null;
        Exception fromRenderer = null;
        int updated = 0;
        surface.Updating += (_, _) => fromHandler = Assert.ThrowsExactly<InvalidOperationException>(() => surface.Update());
        surface.AddRenderer(new TestRenderer(0, (in FrameContext _) => fromRenderer = Assert.ThrowsExactly<InvalidOperationException>(() => surface.Update())));
        surface.Updated += (_, _) => updated++;

        surface.Update();

        Assert.IsNotNull(fromHandler);
        Assert.IsNotNull(fromRenderer);
        Assert.AreEqual(1, updated);
    }

    #endregion

    private sealed class QueueSynchronizationContext : SynchronizationContext
    {
        private readonly ConcurrentQueue<(SendOrPostCallback callback, object state)> _posted = new();

        public override void Post(SendOrPostCallback d, object state) => _posted.Enqueue((d, state));

        public void RunAll()
        {
            while (_posted.TryDequeue(out (SendOrPostCallback callback, object state) posted))
                posted.callback(posted.state);
        }
    }

    private sealed class TestRenderer(int order, TestRenderer.RenderAction render) : ISurfaceRenderer
    {
        public delegate void RenderAction(in FrameContext context);

        public int Order => order;

        public void Render(in FrameContext context) => render(in context);
    }
}
