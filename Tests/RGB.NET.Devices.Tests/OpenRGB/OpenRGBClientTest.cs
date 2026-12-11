using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Devices.OpenRGB;

namespace RGB.NET.Devices.Tests.OpenRGB;

[TestClass]
public class OpenRGBClientTest
{
    #region Tests

    [TestMethod]
    public async Task ACanceledRequestClosesTheConnection()
    {
        await using TestOpenRGBServer server = new() { Controllers = [TestController.Create(6, "Vendor Mouse", "HID: /dev/hidraw2", "", true, new TestZone("Body", 2))], IgnoresControllerData = true };

        Exception closedBy = null;
        await using OpenRGBClient client = await OpenRGBClient.ConnectAsync("127.0.0.1", server.Port, "Test", TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeProvider.System,
                                                                          _ => { }, (_, reason) => closedBy = reason, CancellationToken.None);

        using CancellationTokenSource cts = new();
        Task<byte[]> request = client.GetControllerDataAsync(0, cts.Token);
        await cts.CancelAsync();

        // Its reply could come later and be taken for the one of the next request
        await Assert.ThrowsAsync<OperationCanceledException>(() => request);
        Assert.IsTrue(client.IsClosed);
        Assert.IsInstanceOfType<OperationCanceledException>(closedBy);
    }

    #endregion
}
