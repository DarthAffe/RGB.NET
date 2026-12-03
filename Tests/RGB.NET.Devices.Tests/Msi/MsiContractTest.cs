using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.Msi;
using RGB.NET.Devices.Tests.Contract;

namespace RGB.NET.Devices.Tests.Msi;

[TestClass]
public class MsiContractTest : ProviderContractTest
{
    private protected override ProviderFixture CreateFixture() => new MsiFixture();
}

/// <summary>
/// A mainboard with six LED headers in the fake of Mystic Light. The devices are read once, unplugged devices and a closed MSI Center are noticed by failed writes.
/// </summary>
internal sealed class MsiFixture : ProviderFixture
{
    #region Constants

    public const string DEVICE_TYPE = "MSI_MB";

    #endregion

    #region Properties & Fields

    private readonly FakeTimeProvider _time = new();
    private readonly MsiDeviceProvider _provider;

    public FakeMysticLightSdk Sdk { get; } = new();

    public override IRGBDeviceProvider Provider => _provider;
    public override bool CanReplug => false;
    public override bool CanLoseSession => true;

    // The SDK is not left, the session ends with the library
    public override bool IsReleased => Sdk.FreeAndCheckUnloaded();

    #endregion

    #region Constructors

    public MsiFixture()
    {
        Sdk.AddDevice(DEVICE_TYPE, 6);
        _provider = new MsiDeviceProvider(new MsiDeviceProviderOptions
                                          {
                                              LibrarySearchPaths = { Sdk.Path },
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

        Sdk.RemoveDevice(DEVICE_TYPE);
        await WriteUntilAsync(() => device.ConnectionState == DeviceConnectionState.Disconnected, "the device is disconnected");
    }

    public override Task PlugAsync()
    {
        Sdk.AddDevice(DEVICE_TYPE, 6);
        return Task.CompletedTask;
    }

    public override async Task LoseSessionAsync()
    {
        Sdk.IsRunning = false;
        await WriteUntilAsync(() => Provider.State != ProviderState.Ready, "the session is lost");
        Sdk.IsRunning = true;
    }

    public override void ClearReceived() => Sdk.ClearColors();

    public override bool HasReceived(IRGBDevice device) => HasShown(DEVICE_TYPE, device);

    public bool HasShown(string type, IRGBDevice device)
    {
        Color[] colors = Sdk.GetColors(type);
        return (colors.Length == device.Leds.Count) && colors.All(x => x == COLOR);
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        Sdk.Dispose();
    }

    #endregion
}
