using System.Collections.Concurrent;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using static RGB.NET.Integration.Tests.Pipeline;

namespace RGB.NET.Integration.Tests;

[TestClass]
public class SessionTest
{
    #region Tests

    [TestMethod]
    public async Task RestoredSessionReconcilesWhatChangedMeanwhile()
    {
        await using Pipeline pipeline = new();
        DeviceId kept = pipeline.Provider.SimulateArrive(Layouts.Keyboard(), "kept");
        DeviceId departed = pipeline.Provider.SimulateArrive(Layouts.Mouse(), "departed");
        await pipeline.StartAsync();
        IRGBDevice keptDevice = pipeline.Device(kept);
        IRGBDevice departedDevice = pipeline.Device(departed);
        ConcurrentQueue<DeviceConnectionChangedEventArgs> keptChanges = RecordChanges(keptDevice);
        ConcurrentQueue<DeviceConnectionChangedEventArgs> departedChanges = RecordChanges(departedDevice);
        pipeline.Render(RED);
        await pipeline.WaitForWritesAsync(kept, 3);

        pipeline.Provider.SimulateSessionLost();
        await TestTime.WaitUntilAsync(() => (keptChanges.Count == 1) && (departedChanges.Count == 1));

        // nothing is reported while the session is lost, the snapshot after the reconnect has it all
        pipeline.Provider.SimulateDepart(departed);
        DeviceId arrived = pipeline.Provider.SimulateArrive(Layouts.Keyboard(), "arrived");
        await pipeline.AdvanceUntilAsync(() => pipeline.Provider.State == ProviderState.Unavailable);

        pipeline.Provider.SimulateSessionRestored();
        await pipeline.AdvanceUntilAsync(() => (keptChanges.Count == 2) && (pipeline.Device(arrived) != null));
        await pipeline.WaitForWritesAsync(kept, 6);

        CollectionAssert.AreEqual(new[] { ConnectionChangeReason.SessionLost, ConnectionChangeReason.SessionRestored }, keptChanges.Select(x => x.Reason).ToArray());
        CollectionAssert.AreEqual(All(3, RED_BGRA), pipeline.Write(kept, 2));
        Assert.AreSame(keptDevice, pipeline.Device(kept));

        // missing from the snapshot, so it stays disconnected but attached
        Assert.AreEqual(DeviceConnectionState.Disconnected, departedDevice.ConnectionState);
        Assert.AreSame(departedDevice, pipeline.Device(departed));
        Assert.HasCount(1, departedChanges);
    }

    [TestMethod]
    public async Task UnavailableSessionAddsTheDevicesOnceItConnects()
    {
        await using Pipeline pipeline = new();
        DeviceId id = pipeline.Provider.SimulateArrive(Layouts.Keyboard(), "keyboard");
        pipeline.Provider.SimulateSessionLost();

        ProviderStartResult result = await pipeline.StartAsync();
        Assert.AreEqual(ProviderState.Unavailable, result.State);
        Assert.IsEmpty(pipeline.Surface.Devices);

        pipeline.Provider.SimulateSessionRestored();
        await pipeline.AdvanceUntilAsync(() => pipeline.Device(id) != null);
        pipeline.Render(RED);
        await pipeline.WaitForWritesAsync(id, 3);

        Assert.AreEqual(ProviderState.Ready, pipeline.Provider.State);
    }

    #endregion
}
