using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.CoolerMaster;
using RGB.NET.Devices.Tests.Contract;

namespace RGB.NET.Devices.Tests.CoolerMaster;

[TestClass]
public class CoolerMasterContractTest : ProviderContractTest
{
    private protected override ProviderFixture CreateFixture() => new CoolerMasterFixture();
}

/// <summary>
/// A CK550 with the US layout in the fake of the Cooler Master SDK. The devices are asked for after the USB-devices of the system changed.
/// </summary>
internal sealed class CoolerMasterFixture : ProviderFixture
{
    #region Constants

    public const CoolerMasterDevicesIndexes KEYBOARD = CoolerMasterDevicesIndexes.CK550;

    #endregion

    #region Properties & Fields

    private readonly FakeTimeProvider _time = new();
    private readonly CoolerMasterDeviceProvider _provider;

    public FakeCMSDK Sdk { get; } = new();
    public TestHidDeviceList Devices { get; } = new();

    public override IRGBDeviceProvider Provider => _provider;
    public override bool CanChangeLeds => true;

    // The SDK has no session, the device shows its own effect again
    public override bool IsReleased => !Sdk.IsControlled(KEYBOARD);

    #endregion

    #region Constructors

    public CoolerMasterFixture()
    {
        Sdk.Plug(KEYBOARD, CoolerMasterPhysicalKeyboardLayout.US);
        _provider = new CoolerMasterDeviceProvider(new CoolerMasterDeviceProviderOptions
                                                   {
                                                       LibrarySearchPaths = { Sdk.Path },
                                                       TimeProvider = _time,
                                                       Watch = { Debounce = TimeSpan.Zero }
                                                   });
    }

    #endregion

    #region Methods

    protected override void Step() => _time.Advance(TimeSpan.FromSeconds(1));

    public override Task UnplugAsync()
    {
        Sdk.Unplug(KEYBOARD);
        Devices.RaiseChanged();
        return Task.CompletedTask;
    }

    public override Task PlugAsync()
    {
        Sdk.Plug(KEYBOARD, CoolerMasterPhysicalKeyboardLayout.US);
        Devices.RaiseChanged();
        return Task.CompletedTask;
    }

    // The same keyboard with the EU layout
    public override Task ChangeLedsAsync()
    {
        Sdk.Plug(KEYBOARD, CoolerMasterPhysicalKeyboardLayout.EU);
        Devices.RaiseChanged();
        return Task.CompletedTask;
    }

    public override void ClearReceived() => Sdk.ClearColors();

    public override bool HasReceived(IRGBDevice device) => Sdk.CountColor(KEYBOARD, COLOR) == device.Leds.Count;

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        Devices.Dispose();
        Sdk.Dispose();
    }

    #endregion
}
