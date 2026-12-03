using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.Razer;
using RGB.NET.Devices.Tests.Contract;

namespace RGB.NET.Devices.Tests.Razer;

[TestClass]
public class RazerContractTest : ProviderContractTest
{
    private protected override ProviderFixture CreateFixture() => new RazerFixture();
}

/// <summary>
/// A BlackWidow on the keyboard endpoint of the fake of the Chroma SDK. It is found in the device list, a stopped Chroma service is noticed by a failed write.
/// </summary>
internal sealed class RazerFixture : ProviderFixture
{
    #region Constants

    // red as the SDK takes it, 0x00BBGGRR
    public const uint RED = 0x000000FF;

    #endregion

    #region Properties & Fields

    private readonly FakeTimeProvider _time = new();
    private readonly TestHidDeviceList _devices = new();
    private readonly TestHidDevice _blackWidow = new(RazerDeviceDefinitions.VENDOR_ID, 0x010D);
    private readonly RazerDeviceProvider _provider;

    public FakeRzChromaSDK Sdk { get; } = new();

    public override IRGBDeviceProvider Provider => _provider;
    public override bool CanLoseSession => true;
    public override bool CanChangeLeds => true;

    // the library stays loaded, the provider only leaves the SDK
    public override bool IsReleased => !Sdk.IsInitialized && (Sdk.EffectCount == 0);

    #endregion

    #region Constructors

    public RazerFixture(RazerEndpointType emulatorDevices = RazerEndpointType.None)
    {
        _devices.Add(_blackWidow);
        _provider = new RazerDeviceProvider(new RazerDeviceProviderOptions
                                            {
                                                LibrarySearchPaths = { Sdk.Path },
                                                LoadEmulatorDevices = emulatorDevices,
                                                TimeProvider = _time,
                                                Watch = { Debounce = TimeSpan.Zero }
                                            });
    }

    #endregion

    #region Methods

    // the watcher waits until the device list is quiet
    protected override void Step() => _time.Advance(TimeSpan.FromSeconds(1));

    public override Task UnplugAsync()
    {
        _devices.Remove(_blackWidow);
        return Task.CompletedTask;
    }

    public override Task PlugAsync()
    {
        _devices.Add(_blackWidow);
        return Task.CompletedTask;
    }

    public override async Task LoseSessionAsync()
    {
        Sdk.IsRunning = false;
        await WriteUntilAsync(() => Provider.State != ProviderState.Ready, "the session is lost");
        Sdk.IsRunning = true;
    }

    // a Blade with its own layout on the same endpoint
    public override Task ChangeLedsAsync()
    {
        _devices.Remove(_blackWidow);
        _devices.Add(new TestHidDevice(RazerDeviceDefinitions.VENDOR_ID, 0x029F));
        return Task.CompletedTask;
    }

    public override void ClearReceived() => Sdk.ClearShown();

    // the effect has a color for every LED of the endpoint, the ones of the device are set
    public override bool HasReceived(IRGBDevice device) => HasShown(device, RED);

    public bool HasShown(IRGBDevice device, uint color) => Sdk.GetShown(((RazerRGBDeviceInfo)device.DeviceInfo).EndpointType).Count(x => x == color) == device.Leds.Count;

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        _devices.Dispose();
        Sdk.Dispose();
    }

    #endregion
}
