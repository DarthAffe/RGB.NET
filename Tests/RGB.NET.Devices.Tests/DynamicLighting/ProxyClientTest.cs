using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Devices.DynamicLighting;

namespace RGB.NET.Devices.Tests.DynamicLighting;

[TestClass]
[OSCondition(OperatingSystems.Windows)]
public class ProxyClientTest
{
    #region Constants

    private static readonly TimeSpan WAIT_TIMEOUT = TimeSpan.FromSeconds(5);

    #endregion

    #region Tests

    [TestMethod]
    public async Task ARequestCanceledAfterItWasSentClosesTheConnection()
    {
        await using TestDynamicLightingProxy proxy = new();
        int handle = await proxy.PlugAsync(new TestLampArray("KB", "Test Keyboard", "keyboard", [new TestLamp(10, 10)]));
        TaskCompletionSource answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        proxy.Answering = type => type == "release" ? answer.Task : Task.CompletedTask;

        Handler handler = new();
        await using ProxyClient client = await ProxyClient.ConnectAsync(proxy.PipeName, "Test", TimeSpan.FromSeconds(1), WAIT_TIMEOUT, WAIT_TIMEOUT,
                                                                        TimeProvider.System, handler, CancellationToken.None);
        await client.ClaimAsync(handle, () => true, CancellationToken.None);

        using CancellationTokenSource cancellation = new();
        Task release = client.ReleaseAsync(handle, cancellation.Token);
        await proxy.WaitForAsync(x => x.Contains("\"release\"", StringComparison.Ordinal));
        await cancellation.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => release);
        await handler.Closed.Task.WaitAsync(WAIT_TIMEOUT);

        // The late reply has no request to be taken for
        answer.SetResult();
        await Assert.ThrowsAsync<IOException>(() => client.ClaimAsync(handle, () => true, CancellationToken.None));
    }

    #endregion

    private sealed class Handler : IProxyClientHandler
    {
        public TaskCompletionSource<Exception> Closed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void OnDeviceAdded(ProxyClient client, ProxyDevice device) { }

        public void OnDeviceRemoved(ProxyClient client, ProxyDevice device) { }

        public void OnDeviceChanged(ProxyClient client, ProxyDevice device) { }

        public void OnError(ProxyClient client, ProxyMessage error) { }

        public void OnClosed(ProxyClient client, Exception reason) => Closed.TrySetResult(reason);
    }
}
