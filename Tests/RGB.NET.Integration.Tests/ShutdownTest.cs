using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.Debug;

namespace RGB.NET.Integration.Tests;

/// <summary>
/// Shuts down while frames run back to back on the real clock. Only the wait is bounded by time, the result does not depend on it.
/// </summary>
[TestClass]
public class ShutdownTest
{
    #region Constants

    private const string LONG_TESTS_VARIABLE = "RGBNET_LONG_TESTS";
    private const int LONG_RUNS = 1000;
    private const double MAX_RATE = TimeSpan.TicksPerSecond;

    #endregion

    #region Tests

    [TestMethod]
    public async Task DisposeWhileATriggerRunsAtMaxRate() => await DisposeWhileRunningAsync();

    [TestMethod]
    [TestCategory("Long")]
    public async Task DisposeWhileATriggerRunsAtMaxRateRepeatedly()
    {
        if (Environment.GetEnvironmentVariable(LONG_TESTS_VARIABLE) != "1")
            Assert.Inconclusive($"Long test, set {LONG_TESTS_VARIABLE}=1 to run it.");

        for (int i = 0; i < LONG_RUNS; i++)
            await DisposeWhileRunningAsync();
    }

    [TestMethod]
    public async Task ProviderCanBeDisposedWhileFramesRun()
    {
        TestLogger logger = new();
        RGBSurface surface = new(loggerFactory: logger);
        DebugDeviceProvider provider = Create(logger);
        surface.AddRenderer(new AlternatingRenderer());
        await surface.AddProviderAsync(provider);
        await StartFramesAsync(surface);

        await provider.DisposeAsync().AsTask().WaitAsync(TestTime.TIMEOUT);

        // the frames go on without the devices
        await CountFramesAsync(surface, 10);
        Assert.IsEmpty(surface.Devices);

        await surface.DisposeAsync().AsTask().WaitAsync(TestTime.TIMEOUT);
        CollectionAssert.AreEqual(Array.Empty<string>(), logger.Errors.ToArray());
    }

    #endregion

    #region Methods

    private static async Task DisposeWhileRunningAsync()
    {
        TestLogger logger = new();
        RGBSurface surface = new(loggerFactory: logger);
        DebugDeviceProvider provider = Create(logger);
        surface.AddRenderer(new AlternatingRenderer());
        await surface.AddProviderAsync(provider, options => options.OwnsProvider = true);
        IRGBDevice[] devices = [.. surface.Devices];
        await StartFramesAsync(surface);

        int frames = 0;
        surface.Updated += (_, _) => Interlocked.Increment(ref frames);

        await surface.DisposeAsync().AsTask().WaitAsync(TestTime.TIMEOUT);
        int framesAfterDispose = Volatile.Read(ref frames);

        Assert.AreEqual(ProviderState.Stopped, provider.State);
        Assert.IsTrue(devices.All(x => (x.ConnectionState == DeviceConnectionState.Removed) && (x.Surface == null)));
        Assert.AreEqual(framesAfterDispose, Volatile.Read(ref frames));
        CollectionAssert.AreEqual(Array.Empty<string>(), logger.Errors.ToArray());
    }

    private static DebugDeviceProvider Create(TestLogger logger)
    {
        // nothing is read back and recording allocates on every write
        DebugDeviceProvider provider = new(new DebugProviderOptions { RecordWrites = false }, logger);
        for (int i = 0; i < 5; i++)
            provider.SimulateArrive(Layouts.Keyboard(20), $"keyboard{i}");

        return provider;
    }

    private static async Task StartFramesAsync(RGBSurface surface)
    {
        surface.StartUpdating(MAX_RATE);
        await CountFramesAsync(surface, 20);
    }

    private static async Task<int> CountFramesAsync(RGBSurface surface, int count)
    {
        int frames = 0;
        void OnUpdated(object sender, SurfaceUpdateEventArgs args) => Interlocked.Increment(ref frames);

        surface.Updated += OnUpdated;
        try
        {
            await TestTime.WaitUntilAsync(() => Volatile.Read(ref frames) >= count);
            return Volatile.Read(ref frames);
        }
        finally
        {
            surface.Updated -= OnUpdated;
        }
    }

    #endregion

    #region Types

    private sealed class AlternatingRenderer : ISurfaceRenderer
    {
        public int Order => 0;

        // every frame changes every LED, so the update loops write all the time
        public void Render(in FrameContext context)
        {
            Color color = (context.Time.FrameNumber % 2) == 0 ? Pipeline.RED : Pipeline.BLUE;
            foreach (IRGBDevice device in context.Devices)
                context.GetColors(device).Fill(color);
        }
    }

    #endregion
}
