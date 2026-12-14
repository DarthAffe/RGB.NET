using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;

namespace RGB.NET.Devices.Tests.Contract;

/// <summary>
/// A provider running against the fakes of its hardware or service, with one device. The <see cref="ProviderContractTest"/> drives it.
/// </summary>
internal abstract class ProviderFixture : IAsyncDisposable
{
    #region Constants

    private static readonly TimeSpan WAIT_TIMEOUT = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The color the contract sets on every LED.
    /// </summary>
    public static readonly Color COLOR = Color.FromRgb(255, 0, 0);

    private static readonly Color OTHER_COLOR = Color.FromRgb(0, 0, 255);

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the provider. It is not started yet.
    /// </summary>
    public abstract IRGBDeviceProvider Provider { get; }

    /// <summary>
    /// Gets the surface the provider is added to.
    /// </summary>
    public RGBSurface Surface { get; } = TestSurface.Create();

    /// <summary>
    /// Gets a value indicating whether the session of the provider can be lost, see <see cref="LoseSessionAsync"/>.
    /// </summary>
    public virtual bool CanLoseSession => false;

    /// <summary>
    /// Gets a value indicating whether the device can be unplugged, see <see cref="UnplugAsync"/>.
    /// </summary>
    public virtual bool CanUnplug => true;

    /// <summary>
    /// Gets a value indicating whether a device that is plugged in again is found, see <see cref="PlugAsync"/>.
    /// Providers reading their devices once per session do not find it until the session is connected again.
    /// </summary>
    public virtual bool CanReplug => true;

    /// <summary>
    /// Gets a value indicating whether the LEDs of the device can change, see <see cref="ChangeLedsAsync"/>.
    /// </summary>
    public virtual bool CanChangeLeds => false;

    /// <summary>
    /// Gets a value indicating whether the hardware or service is released, after the provider stopped.
    /// </summary>
    public abstract bool IsReleased { get; }

    #endregion

    #region Methods

    /// <summary>
    /// Unplugs the device, or makes it unreachable.
    /// </summary>
    public virtual Task UnplugAsync() => throw new NotSupportedException();

    /// <summary>
    /// Plugs the device in again. The hardware lost its colors.
    /// </summary>
    public virtual Task PlugAsync() => throw new NotSupportedException();

    /// <summary>
    /// Ends the session of the provider, like a restarted service. The device is still there afterwards.
    /// </summary>
    public virtual Task LoseSessionAsync() => throw new NotSupportedException();

    /// <summary>
    /// Changes the number of LEDs of the device, the way it happens on the hardware.
    /// </summary>
    public virtual Task ChangeLedsAsync() => throw new NotSupportedException();

    /// <summary>
    /// Forgets what the hardware received so far.
    /// </summary>
    public abstract void ClearReceived();

    /// <summary>
    /// Checks if the hardware received <see cref="COLOR"/> for every LED of the device since <see cref="ClearReceived"/>.
    /// </summary>
    public abstract bool HasReceived(IRGBDevice device);

    /// <summary>
    /// Moves the fake time on while waiting, so polls and heartbeats happen. Fixtures using the real time do not.
    /// </summary>
    protected virtual void Step() { }

    /// <summary>
    /// Waits until the condition is met.
    /// </summary>
    public async Task WaitUntilAsync(Func<bool> condition, string description)
    {
        DateTime end = DateTime.UtcNow + WAIT_TIMEOUT;
        while (!condition())
        {
            if (DateTime.UtcNow > end) throw new AssertFailedException($"Waiting until {description} timed out.");

            Step();
            await Task.Delay(10);
        }
    }

    /// <summary>
    /// Writes another color until the condition is met, then the contract color again.
    /// SDKs that do not tell about an unplugged device or a lost session are noticed by a failed write.
    /// </summary>
    protected async Task WriteUntilAsync(Func<bool> condition, string description)
    {
        IRGBDevice device = Provider.Devices.Single();

        device.Submit([.. Enumerable.Repeat(OTHER_COLOR, device.Leds.Count)]);
        Surface.Update();
        await WaitUntilAsync(condition, description);

        // The device keeps the colors while it is away and sends them when it is back
        device.Submit([.. Enumerable.Repeat(COLOR, device.Leds.Count)]);
        Surface.Update();
    }

    public virtual async ValueTask DisposeAsync()
    {
        await Surface.DisposeAsync();
        await Provider.DisposeAsync();
    }

    #endregion
}
