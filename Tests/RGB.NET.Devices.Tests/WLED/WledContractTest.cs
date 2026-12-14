using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.Tests.Contract;
using RGB.NET.Devices.WLED;

namespace RGB.NET.Devices.Tests.WLED;

[TestClass]
public class WledContractTest : ProviderContractTest
{
    private protected override ProviderFixture CreateFixture() => new WledFixture();
}

/// <summary>
/// A WLED strip with three LEDs. Unplugging switches it off, so it stops answering the poll.
/// </summary>
internal sealed class WledFixture : ProviderFixture
{
    #region Properties & Fields

    private readonly FakeTimeProvider _time = new();
    private readonly TestWled _wled = new();
    private bool _hasReceived;

    private readonly WledDeviceProvider _provider;
    public override IRGBDeviceProvider Provider => _provider;
    public override bool CanChangeLeds => true;

    // Nothing is held open
    public override bool IsReleased => true;

    #endregion

    #region Constructors

    public WledFixture()
    {
        _provider = new WledDeviceProvider(new WledDeviceProviderOptions
                                           {
                                               DeviceDefinitions = [new WledDeviceDefinition(_wled.Address)],
                                               // A device that is switched off does not answer, Windows refuses the closed port only after seconds
                                               RequestTimeout = TimeSpan.FromMilliseconds(500),
                                               TimeProvider = _time,
                                               Watch = { PollInterval = TimeSpan.FromSeconds(2), Debounce = TimeSpan.Zero },
                                               SessionRetry = { Enabled = false }
                                           });
    }

    #endregion

    #region Methods

    protected override void Step() => _time.Advance(TimeSpan.FromSeconds(1));

    public override Task UnplugAsync() => _wled.UnplugAsync();

    public override Task PlugAsync()
    {
        _wled.Plug();
        return Task.CompletedTask;
    }

    public override Task ChangeLedsAsync()
    {
        _wled.LedCount = 5;
        return Task.CompletedTask;
    }

    public override void ClearReceived()
    {
        _wled.ReceiveAvailable();
        _hasReceived = false;
    }

    public override bool HasReceived(IRGBDevice device)
    {
        // One DDP packet with the push flag: the header and the colors
        _hasReceived |= _wled.ReceiveAvailable().Any(x => (x.Length == (10 + (device.Leds.Count * 3))) && (x[0] == 0x41) && x.Skip(10).Chunk(3).All(c => c is [255, 0, 0]));
        return _hasReceived;
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _wled.DisposeAsync();
    }

    #endregion
}
