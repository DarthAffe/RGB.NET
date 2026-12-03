using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Tests.TestDevices;

namespace RGB.NET.Core.Tests;

/// <summary>
/// Changes the surface from several threads while frames run. The tests use fixed iteration counts, not timing.
/// </summary>
[TestClass]
public class RGBSurfaceConcurrencyTest
{
    #region Constants

    private static readonly TimeSpan TIMEOUT = TimeSpan.FromSeconds(30);
    private const int WORKERS = 4;
    private const int DEVICES_PER_WORKER = 5;
    private const int LEDS_PER_DEVICE = 5;
    private const int ROUNDS = 200;

    #endregion

    #region Tests

    [TestMethod]
    public void AttachAndDetachWhileFramesRun()
    {
        TestLogger logger = new();
        using RGBSurface surface = new(null, logger);
        TestDevice[] devices = CreateDevices();
        surface.AddRenderer(new FillRenderer(0));

        RunWhileFramesRun(surface, worker =>
        {
            TestDevice[] own = devices.Skip(worker * DEVICES_PER_WORKER).Take(DEVICES_PER_WORKER).ToArray();
            for (int round = 0; round < ROUNDS; round++)
            {
                foreach (TestDevice device in own)
                    surface.Attach(device);
                foreach (TestDevice device in own)
                    Assert.IsTrue(surface.Detach(device));
            }

            foreach (TestDevice device in own)
                surface.Attach(device);
        });

        Assert.HasCount(devices.Length, surface.Devices);
        Assert.IsTrue(devices.All(x => x.Surface == surface));
        Assert.IsEmpty(logger.Entries);
    }

    [TestMethod]
    public void SnapshotsStayConsistentWhileDevicesChange()
    {
        using RGBSurface surface = new();
        TestDevice[] devices = CreateDevices();
        int inconsistent = 0;
        bool isDone = false;

        Task reader = Task.Run(() =>
        {
            while (!Volatile.Read(ref isDone))
            {
                SurfaceLeds leds = surface.Leds;
                int count = 0;
                foreach (Led _ in leds)
                    count++;

                if (((count % LEDS_PER_DEVICE) != 0) || (count != leds.Count))
                    Interlocked.Increment(ref inconsistent);

                _ = surface.Boundary;
                _ = surface.Devices.Sum(x => x.Leds.Count);
            }
        });

        Parallel.For(0, WORKERS, worker =>
        {
            TestDevice[] own = devices.Skip(worker * DEVICES_PER_WORKER).Take(DEVICES_PER_WORKER).ToArray();
            for (int round = 0; round < ROUNDS; round++)
            {
                foreach (TestDevice device in own)
                    surface.Attach(device);
                foreach (TestDevice device in own)
                    surface.Detach(device);
            }
        });

        Volatile.Write(ref isDone, true);
        Assert.IsTrue(reader.Wait(TIMEOUT));
        Assert.AreEqual(0, inconsistent);
        Assert.IsEmpty(surface.Devices);
    }

    [TestMethod]
    public void ColorsMatchTheLedsWhileLedsAreReconfigured()
    {
        TestLogger logger = new();
        using RGBSurface surface = new(null, logger);
        TestDevice[] devices = CreateDevices();
        foreach (TestDevice device in devices)
            surface.Attach(device);

        MatchRenderer renderer = new();
        surface.AddRenderer(renderer);

        RunWhileFramesRun(surface, worker =>
        {
            TestDevice[] own = devices.Skip(worker * DEVICES_PER_WORKER).Take(DEVICES_PER_WORKER).ToArray();
            for (int round = 0; round < ROUNDS; round++)
                foreach (TestDevice device in own)
                {
                    if ((round % 2) == 0)
                        device.ConfigureLeds(leds => leds.Add(LedId.Custom1, new Point(100, 0), new Size(10, 10)));
                    else
                        device.ConfigureLeds(leds => leds.Remove(LedId.Custom1));
                }
        });

        Assert.IsGreaterThan(0, renderer.Frames);
        Assert.AreEqual(0, renderer.Mismatches);
        Assert.IsEmpty(logger.Entries);
    }

    [TestMethod]
    public void EveryReconfigurationIsFlushedWhileFramesRun()
    {
        TestLogger logger = new();
        using RGBSurface surface = new(null, logger);
        TestDevice[] devices = Enumerable.Range(0, WORKERS).Select(x => TestDevice.CreateRow(LEDS_PER_DEVICE, hardwareKey: x.ToString())).ToArray();
        LedCollection[] flushed = new LedCollection[WORKERS];
        for (int i = 0; i < WORKERS; i++)
        {
            int index = i;
            devices[i].FrameCommitted += (_, args) =>
            {
                if (args.IsFlush)
                    Volatile.Write(ref flushed[index], args.Leds);
            };
            surface.Attach(devices[i]);
        }

        RunWhileFramesRun(surface, worker =>
        {
            TestDevice device = devices[worker];
            for (int round = 0; round < ROUNDS; round++)
            {
                if ((round % 2) == 0)
                    device.ConfigureLeds(leds => leds.Add(LedId.Custom1, new Point(100, 0), new Size(10, 10)));
                else
                    device.ConfigureLeds(leds => leds.Remove(LedId.Custom1));

                // a frame racing the reconfiguration must not use up its flush
                LedCollection leds = device.Leds;
                Assert.IsTrue(SpinWait.SpinUntil(() => Volatile.Read(ref flushed[worker]) == leds, TIMEOUT));
            }
        });

        Assert.IsEmpty(logger.Entries);
    }

    [TestMethod]
    public void RenderersChangeWhileFramesRun()
    {
        TestLogger logger = new();
        using RGBSurface surface = new(null, logger);
        foreach (TestDevice device in CreateDevices())
            surface.Attach(device);

        FillRenderer[] kept = Enumerable.Range(0, WORKERS).Select(x => new FillRenderer(WORKERS - x)).ToArray();

        RunWhileFramesRun(surface, worker =>
        {
            for (int round = 0; round < ROUNDS; round++)
            {
                FillRenderer temporary = new(round % 3);
                surface.AddRenderer(temporary);
                Assert.IsTrue(surface.RemoveRenderer(temporary));
            }

            surface.AddRenderer(kept[worker]);
        });

        CollectionAssert.AreEqual(kept.OrderBy(x => x.Order).ToArray(), surface.Renderers.ToArray());
        Assert.IsEmpty(logger.Entries);
    }

    [TestMethod]
    public void DeviceIsAttachedToOnlyOneOfTwoRacingSurfaces()
    {
        using RGBSurface surface1 = new();
        using RGBSurface surface2 = new();
        TestDevice device = TestDevice.CreateRow(LEDS_PER_DEVICE);
        using Barrier barrier = new(2);

        for (int round = 0; round < ROUNDS; round++)
        {
            Task<bool> attach1 = Task.Run(() => TryAttach(surface1, device, barrier));
            Task<bool> attach2 = Task.Run(() => TryAttach(surface2, device, barrier));
            Assert.IsTrue(Task.WaitAll([attach1, attach2], TIMEOUT));

            Assert.AreNotEqual(attach1.Result, attach2.Result);
            RGBSurface winner = attach1.Result ? surface1 : surface2;
            RGBSurface loser = attach1.Result ? surface2 : surface1;
            Assert.AreSame(winner, device.Surface);
            Assert.HasCount(1, winner.Devices);
            Assert.IsEmpty(loser.Devices);

            Assert.IsTrue(winner.Detach(device));
        }
    }

    #endregion

    #region Methods

    private static TestDevice[] CreateDevices()
        => Enumerable.Range(0, WORKERS * DEVICES_PER_WORKER).Select(x => TestDevice.CreateRow(LEDS_PER_DEVICE, hardwareKey: x.ToString())).ToArray();

    private static void RunWhileFramesRun(RGBSurface surface, Action<int> worker)
    {
        bool isDone = false;
        Task frames = Task.Run(() =>
        {
            while (!Volatile.Read(ref isDone))
                surface.Update();
        });

        try
        {
            Parallel.For(0, WORKERS, worker);
        }
        finally
        {
            Volatile.Write(ref isDone, true);
            Assert.IsTrue(frames.Wait(TIMEOUT));
        }
    }

    private static bool TryAttach(RGBSurface surface, IRGBDevice device, Barrier barrier)
    {
        barrier.SignalAndWait(TIMEOUT);
        try
        {
            surface.Attach(device);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    #endregion

    private sealed class FillRenderer(int order) : ISurfaceRenderer
    {
        public int Order => order;

        public void Render(in FrameContext context)
        {
            Core.Color color = new(1f, 1, 0, 0);
            foreach (IRGBDevice device in context.Devices)
                context.GetColors(device).Fill(color);
        }
    }

    private sealed class MatchRenderer : ISurfaceRenderer
    {
        public int Order => 0;
        public int Frames { get; private set; }
        public int Mismatches { get; private set; }

        public void Render(in FrameContext context)
        {
            Frames++;
            foreach (IRGBDevice device in context.Devices)
            {
                Span<Core.Color> colors = context.GetColors(device, out LedCollection leds);
                if (colors.Length != leds.Count)
                    Mismatches++;
            }
        }
    }
}
