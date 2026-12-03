using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.CorsairLegacy;
using RGB.NET.Devices.Tests.Contract;

namespace RGB.NET.Devices.Tests.CorsairLegacy;

[TestClass]
public class CorsairLegacyContractTest : ProviderContractTest
{
    private protected override ProviderFixture CreateFixture() => new CorsairLegacyFixture();
}

/// <summary>
/// A Commander PRO with a LED strip on its channel, in the fake of CUE. CUE does not tell about changes, unplugged devices and a closed CUE are noticed by failed writes.
/// </summary>
internal sealed class CorsairLegacyFixture : ProviderFixture
{
    #region Constants

    public const string DEVICE_ID = "{CORSAIR-LEGACY-1}";

    #endregion

    #region Properties & Fields

    private readonly FakeTimeProvider _time = new();
    private readonly CorsairLegacyDeviceProvider _provider;

    public FakeCUESDK Sdk { get; } = new();

    public override IRGBDeviceProvider Provider => _provider;
    public override bool CanReplug => false;
    public override bool CanLoseSession => true;

    // the SDK has no disconnect, the session ends with the library
    public override bool IsReleased => Sdk.FreeAndCheckUnloaded();

    #endregion

    #region Constructors

    public CorsairLegacyFixture()
    {
        PlugController();

        _provider = new CorsairLegacyDeviceProvider(new CorsairLegacyDeviceProviderOptions
                                                    {
                                                        LibrarySearchPaths = { Sdk.Path },
                                                        TimeProvider = _time,
                                                        Watch = { Debounce = TimeSpan.Zero }
                                                    });
    }

    #endregion

    #region Methods

    private void PlugController()
    {
        Sdk.AddDevice(CorsairDeviceType.CommanderPro, DEVICE_ID, "Commander PRO", CorsairLedId.CustomDeviceChannel1Led1, 10);
        Sdk.SetChannel(DEVICE_ID, 0, (CorsairChannelDeviceType.Strip, 10));
    }

    protected override void Step() => _time.Advance(TimeSpan.FromSeconds(1));

    public override async Task UnplugAsync()
    {
        IRGBDevice device = Provider.Devices.Single();

        Sdk.RemoveDevice(DEVICE_ID);
        await WriteUntilAsync(() => device.ConnectionState == DeviceConnectionState.Disconnected, "the device is disconnected");
    }

    public override Task PlugAsync()
    {
        PlugController();
        return Task.CompletedTask;
    }

    public override async Task LoseSessionAsync()
    {
        Sdk.IsRunning = false;
        await WriteUntilAsync(() => Provider.State != ProviderState.Ready, "the session is lost");
        Sdk.IsRunning = true;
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
        Sdk.Dispose();
    }

    #endregion
}
