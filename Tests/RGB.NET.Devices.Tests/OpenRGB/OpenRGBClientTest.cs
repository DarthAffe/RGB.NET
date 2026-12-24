using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Devices.OpenRGB;

namespace RGB.NET.Devices.Tests.OpenRGB;

[TestClass]
public class OpenRGBClientTest
{
    #region Constants

    private static readonly TimeSpan TIMEOUT = TimeSpan.FromSeconds(5);

    #endregion

    #region Helper

    private static TestController Mouse(string serial) => TestController.Create(6, "Vendor Mouse", "HID: /dev/hidraw2", serial, true, new TestZone("Body", 2));

    private static Task<OpenRGBClient> ConnectAsync(TestOpenRGBServer server, TimeSpan requestTimeout, Action<Exception> onClosed, Action onDeviceListUpdated = null)
        => OpenRGBClient.ConnectAsync("127.0.0.1", server.Port, "Test", TIMEOUT, requestTimeout, TimeProvider.System, _ => onDeviceListUpdated?.Invoke(), (_, reason) => onClosed(reason), CancellationToken.None);

    #endregion

    #region Tests

    [TestMethod]
    public async Task ACanceledRequestKeepsTheConnection()
    {
        TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using TestOpenRGBServer server = new() { Controllers = [Mouse("M1"), Mouse("M2")], ControllerDataGate = gate.Task };

        Exception closedBy = null;
        await using OpenRGBClient client = await ConnectAsync(server, TimeSpan.FromSeconds(30), reason => closedBy = reason);

        using CancellationTokenSource cts = new();
        Task<byte[]> canceled = client.GetControllerDataAsync(0, null, cts.Token);
        await cts.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => canceled);

        // The late reply to the canceled request is not taken for the one of the next request
        Task<byte[]> next = client.GetControllerDataAsync(1, null, CancellationToken.None);
        await Task.Delay(50);
        Assert.IsFalse(next.IsCompleted);
        gate.SetResult();

        CollectionAssert.AreEqual(server.Controllers[1].Serialize(4), await next.WaitAsync(TIMEOUT));
        Assert.IsFalse(client.IsClosed);
        Assert.IsNull(closedBy);
    }

    [TestMethod]
    public async Task ACanceledCountThatIsNeverAnsweredClosesTheConnection()
    {
        await using TestOpenRGBServer server = new() { Controllers = [Mouse("M1")], IgnoresControllerCount = true };

        TaskCompletionSource<Exception> closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using OpenRGBClient client = await ConnectAsync(server, TimeSpan.FromMilliseconds(300), closed.SetResult);

        using CancellationTokenSource cts = new();
        Task<int> canceled = client.GetControllerCountAsync(cts.Token);
        await cts.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => canceled);

        Assert.IsInstanceOfType<TimeoutException>(await closed.Task.WaitAsync(TIMEOUT));
        Assert.IsTrue(client.IsClosed);
    }

    [TestMethod]
    public async Task ALateReplyIsNotTakenForAnotherController()
    {
        TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using TestOpenRGBServer server = new() { Controllers = [Mouse("M1"), Mouse("M2")], ControllerDataGate = gate.Task };

        Exception closedBy = null;
        await using OpenRGBClient client = await ConnectAsync(server, TimeSpan.FromMilliseconds(300), reason => closedBy = reason);

        await Assert.ThrowsExactlyAsync<TimeoutException>(() => client.GetControllerDataAsync(0, null, CancellationToken.None));

        Task<byte[]> next = client.GetControllerDataAsync(1, null, CancellationToken.None);
        gate.SetResult();

        CollectionAssert.AreEqual(server.Controllers[1].Serialize(4), await next.WaitAsync(TIMEOUT));
        Assert.IsFalse(client.IsClosed);
        Assert.IsNull(closedBy);
    }

    [TestMethod]
    public async Task AMissedRequestIsSentAgain()
    {
        await using TestOpenRGBServer server = new() { Controllers = [Mouse("M1")], MissedControllerDataRequests = 2 };
        await using OpenRGBClient client = await ConnectAsync(server, TIMEOUT, _ => { });

        CollectionAssert.AreEqual(server.Controllers[0].Serialize(4), await client.GetControllerDataAsync(0, null, CancellationToken.None));
        Assert.AreEqual(3, server.Packets.Count(x => x.Command == TestOpenRGBServer.REQUEST_CONTROLLER_DATA));
    }

    [TestMethod]
    public async Task AChangedDeviceListEndsTheRequest()
    {
        await using TestOpenRGBServer server = new() { Controllers = [Mouse("M1")], IgnoresControllerData = true };

        int updates = 0;
        await using OpenRGBClient client = await ConnectAsync(server, TimeSpan.FromSeconds(30), _ => { }, () => updates++);

        int version = client.DeviceListVersion;
        Task<byte[]> pending = client.GetControllerDataAsync(0, version, CancellationToken.None);
        await server.WaitForPacketAsync(x => x.Command == TestOpenRGBServer.REQUEST_CONTROLLER_DATA);
        await server.SendDeviceListUpdatedAsync();

        Assert.IsNull(await pending.WaitAsync(TIMEOUT));
        Assert.AreEqual(1, updates);
        Assert.AreEqual(version + 1, client.DeviceListVersion);

        // The index belongs to the old list
        Assert.IsNull(await client.GetControllerDataAsync(0, version, CancellationToken.None).WaitAsync(TIMEOUT));
        Assert.IsFalse(client.IsClosed);
    }

    #endregion
}
