using System.Collections.Concurrent;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using static RGB.NET.Integration.Tests.Pipeline;

namespace RGB.NET.Integration.Tests;

[TestClass]
public class WriteFailureTest
{
    #region Tests

    [TestMethod]
    public async Task RetriedWritesSendTheLatestFrame()
    {
        await using Pipeline pipeline = new();
        DeviceId id = pipeline.Provider.SimulateArrive(Layouts.Keyboard(), "keyboard");
        await pipeline.StartAsync();
        ConcurrentQueue<DeviceConnectionChangedEventArgs> changes = RecordChanges(pipeline.Device(id));

        // fewer failures than FailuresUntilDisconnected keep the device connected
        pipeline.Provider.FailNextWrites(id, 2);
        pipeline.Render(RED);
        pipeline.Render(BLUE);
        await pipeline.AdvanceUntilAsync(() => pipeline.Provider.GetWrites(id).Length == 3);

        Assert.IsEmpty(changes);
        CollectionAssert.AreEqual(All(3, BLUE_BGRA), pipeline.Write(id, 1));
    }

    [TestMethod]
    public async Task GoneDeviceIsDisconnectedRightAway()
    {
        await using Pipeline pipeline = new();
        DeviceId id = pipeline.Provider.SimulateArrive(Layouts.Keyboard(), "keyboard");
        await pipeline.StartAsync();
        IRGBDevice device = pipeline.Device(id);
        ConcurrentQueue<DeviceConnectionChangedEventArgs> changes = RecordChanges(device);

        pipeline.Provider.FailNextWrites(id, 1, UpdateResult.DeviceGone);
        pipeline.Render(RED);
        await TestTime.WaitUntilAsync(() => !changes.IsEmpty);

        Assert.AreEqual(ConnectionChangeReason.Departed, changes.Single().Reason);
        Assert.AreEqual(DeviceConnectionState.Disconnected, device.ConnectionState);
        Assert.AreSame(device, pipeline.Surface.Devices.Single());
    }

    [TestMethod]
    public async Task LostSessionResultReconnectsTheProvider()
    {
        await using Pipeline pipeline = new();
        DeviceId id = pipeline.Provider.SimulateArrive(Layouts.Keyboard(), "keyboard");
        await pipeline.StartAsync();
        ConcurrentQueue<DeviceConnectionChangedEventArgs> changes = RecordChanges(pipeline.Device(id));
        ConcurrentQueue<ProviderState> states = new();
        pipeline.Provider.StateChanged += (_, args) => states.Enqueue(args.NewState);

        pipeline.Provider.FailNextWrites(id, 1, UpdateResult.SessionLost);
        pipeline.Render(RED);

        // the session itself is still there, so the retry connects and the frame is sent again
        await pipeline.AdvanceUntilAsync(() => (changes.Count == 2) && (pipeline.Provider.GetWrites(id).Length >= 3));

        CollectionAssert.AreEqual(new[] { ProviderState.Lost, ProviderState.Connecting, ProviderState.Ready }, states.ToArray());
        CollectionAssert.AreEqual(new[] { ConnectionChangeReason.SessionLost, ConnectionChangeReason.SessionRestored }, changes.Select(x => x.Reason).ToArray());
        CollectionAssert.AreEqual(All(3, RED_BGRA), pipeline.Write(id, 1));
    }

    #endregion
}
