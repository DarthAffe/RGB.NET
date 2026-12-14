using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.LIFX;
using RGB.NET.Devices.Tests.Contract;

namespace RGB.NET.Devices.Tests.LIFX;

[TestClass]
public class LifxContractTest : ProviderContractTest
{
    private protected override ProviderFixture CreateFixture() => new LifxFixture();
}

/// <summary>
/// A LIFX strip with three zones. Unplugging switches it off, so it stops answering the poll.
/// </summary>
internal sealed class LifxFixture : ProviderFixture
{
    #region Properties & Fields

    private readonly FakeTimeProvider _time = new();
    private readonly TestLifx _lifx = new() { Kind = TestLifxKind.ExtendedStrip, ZoneCount = 3 };
    private bool _hasReceived;

    private readonly LifxDeviceProvider _provider;
    public override IRGBDeviceProvider Provider => _provider;
    public override bool CanChangeLeds => true;

    // Nothing is held open
    public override bool IsReleased => true;

    #endregion

    #region Constructors

    public LifxFixture()
    {
        _provider = new LifxDeviceProvider(new LifxDeviceProviderOptions
                                           {
                                               DeviceDefinitions = [new LifxDeviceDefinition(_lifx.Address)],
                                               RequestTimeout = TimeSpan.FromMilliseconds(300),
                                               TimeProvider = _time,
                                               Watch = { PollInterval = TimeSpan.FromSeconds(2), Debounce = TimeSpan.Zero },
                                               SessionRetry = { Enabled = false }
                                           });
    }

    #endregion

    #region Methods

    protected override void Step() => _time.Advance(TimeSpan.FromSeconds(1));

    public override Task UnplugAsync()
    {
        _lifx.Unplug();
        return Task.CompletedTask;
    }

    public override Task PlugAsync()
    {
        _lifx.Plug();
        return Task.CompletedTask;
    }

    public override Task ChangeLedsAsync()
    {
        _lifx.ZoneCount = 5;
        return Task.CompletedTask;
    }

    public override void ClearReceived()
    {
        _lifx.ReceiveAvailable();
        _hasReceived = false;
    }

    public override bool HasReceived(IRGBDevice device)
    {
        // One SetExtendedColorZones with all zones red at full brightness
        _hasReceived |= _lifx.ReceiveAvailable().Any(x => (TestLifx.GetType(x) == 510) && (x[36 + 7] == device.Leds.Count)
                                                       && TestLifx.ReadColors(x, 36 + 8, device.Leds.Count).All(c => c == (0, 65535, 65535, 6500)));
        return _hasReceived;
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        _lifx.Dispose();
    }

    #endregion
}
