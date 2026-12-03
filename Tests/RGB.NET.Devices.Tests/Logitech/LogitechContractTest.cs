using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.Logitech;
using RGB.NET.Devices.Tests.Contract;

namespace RGB.NET.Devices.Tests.Logitech;

[TestClass]
public class LogitechContractTest : ProviderContractTest
{
    private protected override ProviderFixture CreateFixture() => new LogitechFixture();
}

/// <summary>
/// A G213 with five zones, in the fake of the LED SDK. It is found in the device list, a closed G HUB is noticed by a failed write.
/// </summary>
internal sealed class LogitechFixture : ProviderFixture
{
    #region Constants

    // Red as the SDK takes it, in percent
    private static readonly (int, int, int) RED = (100, 0, 0);

    #endregion

    #region Properties & Fields

    private readonly FakeTimeProvider _time = new();
    private readonly TestHidDevice _g213 = new(LogitechDeviceDefinitions.VENDOR_ID, 0xC336);
    private readonly LogitechDeviceProvider _provider;

    public FakeLogitechLedSdk Sdk { get; } = new();
    public TestHidDeviceList Devices { get; } = new();

    public override IRGBDeviceProvider Provider => _provider;
    public override bool CanLoseSession => true;

    // The lighting of G HUB is shown again before the SDK is left
    public override bool IsReleased => !Sdk.IsInitialized && Sdk.IsRestored;

    #endregion

    #region Constructors

    public LogitechFixture()
    {
        Devices.Add(_g213);
        _provider = new LogitechDeviceProvider(new LogitechDeviceProviderOptions
                                               {
                                                   LibrarySearchPaths = { Sdk.Path },
                                                   TimeProvider = _time,
                                                   Watch = { Debounce = TimeSpan.Zero }
                                               });
    }

    #endregion

    #region Methods

    // The watcher waits until the device list is quiet
    protected override void Step() => _time.Advance(TimeSpan.FromSeconds(1));

    public override Task UnplugAsync()
    {
        Devices.Remove(_g213);
        return Task.CompletedTask;
    }

    public override Task PlugAsync()
    {
        Devices.Add(_g213);
        return Task.CompletedTask;
    }

    public override async Task LoseSessionAsync()
    {
        Sdk.IsRunning = false;
        await WriteUntilAsync(() => Provider.State != ProviderState.Ready, "the session is lost");
        Sdk.IsRunning = true;
    }

    public override void ClearReceived() => Sdk.ClearLighting();

    public override bool HasReceived(IRGBDevice device) => Sdk.CountZones(LogitechDeviceType.Keyboard, RED) == device.Leds.Count;

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        Devices.Dispose();
        Sdk.Dispose();
    }

    #endregion
}
