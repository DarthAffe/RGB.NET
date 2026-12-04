using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.Nanoleaf;
using RGB.NET.Devices.Tests.Contract;

namespace RGB.NET.Devices.Tests.Nanoleaf;

[TestClass]
public class NanoleafContractTest : ProviderContractTest
{
    private protected override ProviderFixture CreateFixture() => new NanoleafFixture();
}

/// <summary>
/// A Canvas with three squares. Unplugging switches it off, so it stops answering the poll and loses the external control.
/// </summary>
internal sealed class NanoleafFixture : ProviderFixture
{
    #region Properties & Fields

    private readonly FakeTimeProvider _time = new();
    private readonly TestNanoleaf _nanoleaf = new();
    private bool _hasReceived;

    private readonly NanoleafDeviceProvider _provider;
    public override IRGBDeviceProvider Provider => _provider;
    public override bool CanChangeLeds => true;

    // The device shows its effect again
    public override bool IsReleased => !_nanoleaf.IsStreaming && (_nanoleaf.Effect == "Northern Lights");

    #endregion

    #region Constructors

    public NanoleafFixture()
    {
        _provider = new NanoleafDeviceProvider(new NanoleafDeviceProviderOptions
                                               {
                                                   DeviceDefinitions = [new NanoleafDeviceDefinition(_nanoleaf.Address, TestNanoleaf.AUTH_TOKEN)],
                                                   RequestTimeout = TimeSpan.FromSeconds(2),
                                                   TimeProvider = _time,
                                                   Watch = { PollInterval = TimeSpan.FromSeconds(2), Debounce = TimeSpan.Zero },
                                                   SessionRetry = { Enabled = false }
                                               });
    }

    #endregion

    #region Methods

    protected override void Step() => _time.Advance(TimeSpan.FromSeconds(1));

    public override Task UnplugAsync() => _nanoleaf.UnplugAsync();

    public override Task PlugAsync()
    {
        _nanoleaf.Plug();
        return Task.CompletedTask;
    }

    public override Task ChangeLedsAsync()
    {
        _nanoleaf.ChangePanels(x => x.Add(new TestPanel(40, 350, 50)));
        return Task.CompletedTask;
    }

    public override void ClearReceived()
    {
        _nanoleaf.ReceiveAvailable();
        _hasReceived = false;
    }

    public override bool HasReceived(IRGBDevice device)
    {
        // One frame with all panels red
        _hasReceived |= _nanoleaf.ReceiveAvailable().Any(x => (TestNanoleaf.ReadFrame(x).Length == device.Leds.Count) && TestNanoleaf.IsAll(x, 255, 0, 0));
        return _hasReceived;
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _nanoleaf.DisposeAsync();
    }

    #endregion
}
