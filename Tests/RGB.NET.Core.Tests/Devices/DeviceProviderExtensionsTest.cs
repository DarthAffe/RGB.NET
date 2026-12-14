using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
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
    public async Task StopStopsTheProvider()
    {
        await using TestDeviceProvider provider = Create(false, "a");
        provider.Start();
        IRGBDevice device = provider.Devices.Single();

        provider.Stop();

        Assert.AreEqual(ProviderState.Stopped, provider.State);
        Assert.AreEqual(DeviceConnectionState.Removed, device.ConnectionState);
        Assert.IsEmpty(provider.Devices);
    }

    [TestMethod]
    public async Task ReleaseAndResumeControlSwitchTheDevices()
    {
        await using TestDeviceProvider provider = Create(true, "a");
        provider.Start();
        IRGBDevice device = provider.Devices.Single();

        provider.ReleaseControl();
        Assert.AreEqual(DeviceConnectionState.Suspended, device.ConnectionState);

        provider.ResumeControl();
        Assert.AreEqual(DeviceConnectionState.Connected, device.ConnectionState);
        CollectionAssert.AreEqual(new[] { "release", "resume" }, provider.Calls.TakeLast(2).ToArray());
    }

    [TestMethod]
    public async Task ReleaseControlRethrowsTheExceptionOfReleaseControlAsync()
    {
        await using TestDeviceProvider provider = Create(true, "a");
        provider.OnRelease = () => throw new NotSupportedException("SDK refused.");
        provider.OnResume = () => throw new NotSupportedException("SDK refused.");
        provider.Start();

        Assert.ThrowsExactly<NotSupportedException>(provider.ReleaseControl);
        provider.OnRelease = null;
        provider.ReleaseControl();
        Assert.ThrowsExactly<NotSupportedException>(provider.ResumeControl);
    }

    [TestMethod]
    public async Task BlockingCallsFromAnEventHandlerThrow()
    {
        await using TestDeviceProvider provider = Create(true, "a");
        await using TestDeviceProvider other = Create(true, "b");
        ConcurrentQueue<string> failed = new();
        void TryCall(string name, Action call)
        {
            try
            {
                call();
            }
            catch (InvalidOperationException)
            {
                failed.Enqueue(name);
            }
        }

        provider.DevicesChanged += (_, _) =>
        {
            TryCall(nameof(DeviceProviderExtensions.Start), () => other.Start());
            TryCall(nameof(DeviceProviderExtensions.Stop), provider.Stop);
            TryCall(nameof(DeviceProviderExtensions.ReleaseControl), provider.ReleaseControl);
            TryCall(nameof(DeviceProviderExtensions.ResumeControl), provider.ResumeControl);
        };

        await provider.StartAsync();

        CollectionAssert.AreEqual(new[] { "Start", "Stop", "ReleaseControl", "ResumeControl" }, failed.ToArray());
        Assert.AreEqual(ProviderState.Ready, provider.State);
        Assert.AreEqual(ProviderState.Stopped, other.State);
    }

    [TestMethod]
    public void StartThrowsOnNullProvider() => Assert.ThrowsExactly<ArgumentNullException>(() => DeviceProviderExtensions.Start(null));

    #endregion

    #region Methods

    private static TestDeviceProvider Create(bool supportsHandoff, params string[] keys)
        => new(new RGBDeviceProviderOptions { TimeProvider = new FakeTimeProvider() })
           {
               SupportsHandoff = supportsHandoff,
               Present = [.. keys.Select(x => new TestDescriptor(x))]
           };

    #endregion

    /// <summary>
    /// Like a blocked UI thread: posted continuations never run.
    /// </summary>
    private sealed class NonPumpingSynchronizationContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object state) { }
    }
}
