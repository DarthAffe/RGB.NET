using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Tests.TestDevices;

namespace RGB.NET.Core.Tests.Devices;

[TestClass]
public class DeviceProviderExtensionsTest
{
    #region Constants

    private static readonly TimeSpan TIMEOUT = TimeSpan.FromSeconds(10);

    #endregion

    #region Tests

    [TestMethod]
    public void StartReturnsTheResultOfStartAsync()
    {
        ProviderStartResult expected = new(ProviderState.Unavailable, [], [new ProviderProblem(null, ProviderProblemKind.SdkNotFound, "Not found")]);
        TestProvider provider = new() { StartHandler = () => Task.FromResult(expected) };

        Assert.AreSame(expected, provider.Start());
    }

    [TestMethod]
    public void StartRethrowsTheExceptionOfStartAsync()
    {
        TestProvider provider = new() { StartHandler = () => Task.FromException<ProviderStartResult>(new InvalidOperationException("Already started.")) };

        Assert.ThrowsExactly<InvalidOperationException>(() => provider.Start());
    }

    [TestMethod]
    public void StartDoesNotDeadlockOnASynchronizationContext()
    {
        ProviderStartResult expected = new(ProviderState.Ready, [], []);
        TestProvider provider = new()
        {
            StartHandler = async () =>
            {
                await Task.Yield();
                return expected;
            }
        };

        ProviderStartResult result = null;
        Thread thread = new(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new NonPumpingSynchronizationContext());
            result = provider.Start();
        }) { IsBackground = true };
        thread.Start();

        Assert.IsTrue(thread.Join(TIMEOUT));
        Assert.AreSame(expected, result);
    }

    [TestMethod]
    public void StartThrowsOnNullProvider() => Assert.ThrowsExactly<ArgumentNullException>(() => DeviceProviderExtensions.Start(null));

    #endregion

    #region Types

    /// <summary>
    /// Like a blocked UI thread: posted continuations never run.
    /// </summary>
    private sealed class NonPumpingSynchronizationContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object state) { }
    }

    #endregion
}
