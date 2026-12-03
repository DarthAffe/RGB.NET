using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.Asus;
using RGB.NET.Devices.Tests.Contract;

namespace RGB.NET.Devices.Tests.Asus;

[TestClass]
public class AsusContractTest : ProviderContractTest
{
    private protected override ProviderFixture CreateFixture() => new AsusFixture();
}

/// <summary>
/// A mainboard with five lights in the fake of the Aura SDK. The devices are read once, unplugged devices and a stopped Aura service are noticed by failed writes.
/// </summary>
internal sealed class AsusFixture : ProviderFixture
{
    #region Constants

    public const string DEVICE_NAME = "Mainboard";

    #endregion

    #region Properties & Fields

    private readonly FakeTimeProvider _time = new();
    private readonly AsusDeviceProvider _provider;

    public FakeAuraSdk Sdk { get; } = new();

    public override IRGBDeviceProvider Provider => _provider;
    public override bool CanReplug => false;
    public override bool CanLoseSession => true;
    public override bool IsReleased => !Sdk.IsControlled;

    #endregion

    #region Constructors

    public AsusFixture()
    {
        Sdk.AddDevice(AsusDeviceType.MB_RGB, DEVICE_NAME, 5);
        _provider = new AsusDeviceProvider(new AsusDeviceProviderOptions
                                           {
                                               TimeProvider = _time,
                                               Watch = { Debounce = TimeSpan.Zero }
                                           });
    }

    #endregion

    #region Methods

    protected override void Step() => _time.Advance(TimeSpan.FromSeconds(1));

    public override async Task UnplugAsync()
    {
        IRGBDevice device = Provider.Devices.Single();

        Sdk.RemoveDevice(DEVICE_NAME);
        await WriteUntilAsync(() => device.ConnectionState == DeviceConnectionState.Disconnected, "the device is disconnected");
    }

    public override Task PlugAsync()
    {
        Sdk.AddDevice(AsusDeviceType.MB_RGB, DEVICE_NAME, 5);
        return Task.CompletedTask;
    }

    public override async Task LoseSessionAsync()
    {
        Sdk.IsRunning = false;
        await WriteUntilAsync(() => Provider.State != ProviderState.Ready, "the session is lost");
        Sdk.IsRunning = true;
    }

    public override void ClearReceived() => Sdk.ClearColors();

    public override bool HasReceived(IRGBDevice device) => Sdk.CountShown(DEVICE_NAME, COLOR) == device.Leds.Count;

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        Sdk.Dispose();
    }

    #endregion
}
