using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.Tests.Contract;
using RGB.NET.Devices.Wooting;

namespace RGB.NET.Devices.Tests.Wooting;

[TestClass]
public class WootingContractTest : ProviderContractTest
{
    private protected override ProviderFixture CreateFixture() => new WootingFixture();
}

/// <summary>
/// A Wooting Two HE in the fake of the native SDK. The SDK does not tell about unplugged keyboards, they are noticed by a failed write.
/// Plugged keyboards are found after the USB-devices of the system changed.
/// </summary>
internal sealed class WootingFixture : ProviderFixture
{
    #region Constants

    public const string DEVICE_ID = "KB1";

    #endregion

    #region Properties & Fields

    private readonly FakeTimeProvider _time = new();
    private readonly TestHidDeviceList _devices = new();

    public FakeWootingRgbSdk Sdk { get; } = new();

    private readonly WootingDeviceProvider _provider;
    public override IRGBDeviceProvider Provider => _provider;

    // Closing the SDK gives the keyboards their own colors back
    public override bool IsReleased => !Sdk.IsOpen && Sdk.IsReset(DEVICE_ID);

    #endregion

    #region Constructors

    public WootingFixture()
    {
        PlugKeyboard();
        _provider = new WootingDeviceProvider(new WootingDeviceProviderOptions
                                              {
                                                  LibrarySearchPaths = { Sdk.Path },
                                                  TimeProvider = _time,
                                                  Watch = { Debounce = TimeSpan.Zero }
                                              });
    }

    #endregion

    #region Methods

    private void PlugKeyboard() => Sdk.Plug(DEVICE_ID, "Wooting Two HE", WootingDeviceType.Keyboard, WootingLayoutType.ISO);

    protected override void Step() => Advance();

    public void Advance() => _time.Advance(TimeSpan.FromSeconds(1));

    public void RaiseDevicesChanged() => _devices.RaiseChanged();

    public override async Task UnplugAsync()
    {
        IRGBDevice device = Provider.Devices.Single();

        // The SDK still has the keyboard open, the change of the USB-devices does not show it
        Sdk.Unplug(DEVICE_ID);
        _devices.RaiseChanged();
        await WriteUntilAsync(() => device.ConnectionState == DeviceConnectionState.Disconnected, "the device is disconnected");
    }

    public override Task PlugAsync()
    {
        PlugKeyboard();
        _devices.RaiseChanged();
        return Task.CompletedTask;
    }

    public override void ClearReceived() => Sdk.ClearColors();

    public override bool HasReceived(IRGBDevice device) => HasShown(DEVICE_ID, device, COLOR);

    public bool HasShown(string id, IRGBDevice device, Color color) => Sdk.GetColors(id).Count(x => x == color) == device.Leds.Count;

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        _devices.Dispose();
        Sdk.Dispose();
    }

    #endregion
}
