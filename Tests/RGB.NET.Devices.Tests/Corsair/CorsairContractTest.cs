using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.Corsair;
using RGB.NET.Devices.Tests.Contract;

namespace RGB.NET.Devices.Tests.Corsair;

[TestClass]
public class CorsairContractTest : ProviderContractTest
{
    private protected override ProviderFixture CreateFixture() => new CorsairFixture();
}

/// <summary>
/// A Commander PRO with a LED strip on its channel, in the fake of iCUE. iCUE tells about unplugged devices and ended sessions.
/// </summary>
internal sealed class CorsairFixture : ProviderFixture
{
    #region Constants

    public const string DEVICE_ID = "{CORSAIR-1}";

    #endregion

    #region Properties & Fields

    private readonly FakeTimeProvider _time = new();
    private readonly TestHidDeviceList _devices;

    public FakeICUESDK Sdk { get; } = new();

    private readonly CorsairDeviceProvider _provider;
    public override IRGBDeviceProvider Provider => _provider;
    public override bool CanLoseSession => true;
    public override bool CanChangeLeds => true;
    public override bool IsReleased => !Sdk.IsConnected && !Sdk.IsControlled(DEVICE_ID);

    #endregion

    #region Constructors

    public CorsairFixture()
    {
        PlugController(10);

        // The provider reads its devices after USB-changes as well, the ones of this machine are not wanted
        _devices = new TestHidDeviceList();
        _provider = new CorsairDeviceProvider(new CorsairDeviceProviderOptions
                                              {
                                                  LibrarySearchPaths = { Sdk.Path },
                                                  TimeProvider = _time,
                                                  Watch = { Debounce = TimeSpan.Zero }
                                              });
    }

    #endregion

    #region Methods

    private void PlugController(int stripLedCount)
    {
        Sdk.AddDevice(CorsairDeviceType.FanLedController, DEVICE_ID, "SERIAL1", "Commander PRO", CorsairLedGroup.DIY_Channel1, 0);
        Sdk.SetChannel(DEVICE_ID, 0, (CorsairChannelDeviceType.Strip, stripLedCount));
    }

    protected override void Step() => _time.Advance(TimeSpan.FromSeconds(1));

    public override Task UnplugAsync()
    {
        Sdk.RemoveDevice(DEVICE_ID);
        return Task.CompletedTask;
    }

    public override Task PlugAsync()
    {
        PlugController(10);
        return Task.CompletedTask;
    }

    public override Task LoseSessionAsync()
    {
        Sdk.LoseSession();
        return Task.CompletedTask;
    }

    // A longer strip on the same channel
    public override Task ChangeLedsAsync()
    {
        Sdk.SetChannel(DEVICE_ID, 0, (CorsairChannelDeviceType.Strip, 20));
        return Task.CompletedTask;
    }

    public override void ClearReceived() => Sdk.ClearColors();

    public override bool HasReceived(IRGBDevice device)
    {
        Color[] colors = Sdk.GetColors(DEVICE_ID);
        return (colors.Length == device.Leds.Count) && colors.All(x => x == COLOR);
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        _devices.Dispose();
        Sdk.Dispose();
    }

    #endregion
}
