using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;

namespace RGB.NET.Integration.Tests;

[TestClass]
public class EventContextTest
{
    #region Tests

    [TestMethod]
    public async Task StructuralEventsArePostedToTheContext()
    {
        QueueContext context = new();
        await using Pipeline pipeline = new(surfaceOptions: new SurfaceOptions { EventContext = context });
        await pipeline.StartAsync();
        ConcurrentQueue<(string Event, int Thread)> events = new();
        pipeline.Surface.DevicesChanged += (_, _) => events.Enqueue((nameof(RGBSurface.DevicesChanged), Environment.CurrentManagedThreadId));
        pipeline.Surface.LayoutChanged += (_, _) => events.Enqueue((nameof(RGBSurface.LayoutChanged), Environment.CurrentManagedThreadId));

        DeviceId id = pipeline.Provider.SimulateArrive(Layouts.Keyboard(), "keyboard");
        await pipeline.AdvanceUntilAsync(() => context.Count == 2);

        // attached on the reconciler thread, raised once the context runs them
        Assert.IsNotNull(pipeline.Device(id));
        Assert.IsEmpty(events);

        context.RunPending();

        int thread = Environment.CurrentManagedThreadId;
        CollectionAssert.AreEqual(new[] { (nameof(RGBSurface.DevicesChanged), thread), (nameof(RGBSurface.LayoutChanged), thread) }, events.ToArray());
    }

    [TestMethod]
    public async Task FrameEventsAreNotPosted()
    {
        QueueContext context = new();
        await using Pipeline pipeline = new(surfaceOptions: new SurfaceOptions { EventContext = context });
        int updated = 0;
        pipeline.Surface.Updated += (_, _) => updated++;

        pipeline.Render(Pipeline.RED);

        Assert.AreEqual(1, updated);
        Assert.AreEqual(0, context.Count);
    }

    [TestMethod]
    public async Task ThrowingHandlersDontStopTheReconciler()
    {
        // without a context the handlers run on the reconciler thread
        await using Pipeline pipeline = new();
        await pipeline.StartAsync();
        pipeline.Surface.DevicesChanged += (_, _) => throw new InvalidOperationException("Handler failed.");
        pipeline.Provider.DevicesChanged += (_, _) => throw new InvalidOperationException("Handler failed.");

        DeviceId a = pipeline.Provider.SimulateArrive(Layouts.Keyboard(), "a");
        await pipeline.AdvanceUntilAsync(() => pipeline.Device(a) != null);
        pipeline.Device(a).ConnectionChanged += (_, _) => throw new InvalidOperationException("Handler failed.");

        pipeline.Provider.SimulateDepart(a);
        DeviceId b = pipeline.Provider.SimulateArrive(Layouts.Keyboard(), "b");
        await pipeline.AdvanceUntilAsync(() => (pipeline.Device(b) != null) && (pipeline.Device(a).ConnectionState == DeviceConnectionState.Disconnected));

        // two surface and two provider DevicesChanged, one ConnectionChanged
        await TestTime.WaitUntilAsync(() => (pipeline.Logger.Count(1003) == 2) && (pipeline.Logger.Count(2040) == 3));
        Assert.HasCount(2, pipeline.Surface.Devices);
    }

    [TestMethod]
    public async Task PostedHandlerFailuresAreLogged()
    {
        QueueContext context = new();
        await using Pipeline pipeline = new(surfaceOptions: new SurfaceOptions { EventContext = context });
        await pipeline.StartAsync();
        pipeline.Surface.DevicesChanged += (_, _) => throw new InvalidOperationException("Handler failed.");

        // only subscribed events are posted
        pipeline.Provider.SimulateArrive(Layouts.Keyboard(), "a");
        await pipeline.AdvanceUntilAsync(() => context.Count == 1);
        context.RunPending();

        Assert.AreEqual(1, pipeline.Logger.Count(1003));
    }

    #endregion

    #region Types

    /// <summary>
    /// A context that collects the posted callbacks until <see cref="RunPending"/> runs them on the calling thread, like a UI dispatcher.
    /// </summary>
    private sealed class QueueContext : SynchronizationContext
    {
        private readonly ConcurrentQueue<(SendOrPostCallback Callback, object State)> _pending = new();

        public int Count => _pending.Count;

        public override void Post(SendOrPostCallback d, object state) => _pending.Enqueue((d, state));

        public override void Send(SendOrPostCallback d, object state) => throw new NotSupportedException();

        public void RunPending()
        {
            while (_pending.TryDequeue(out (SendOrPostCallback Callback, object State) item))
                item.Callback(item.State);
        }
    }

    #endregion
}
