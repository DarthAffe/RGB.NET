using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.PhilipsHue;
using RGB.NET.Devices.Tests.Contract;

namespace RGB.NET.Devices.Tests.PhilipsHue;

[TestClass]
public class PhilipsHueContractTest : ProviderContractTest
{
    private protected override ProviderFixture CreateFixture() => new PhilipsHueFixture();
}

/// <summary>
/// A bridge with a TV area of three lights. Unplugging switches it off, so it stops answering the poll and forgets the streaming.
/// </summary>
internal sealed class PhilipsHueFixture : ProviderFixture
{
    #region Properties & Fields

    private readonly FakeTimeProvider _time = new();
    private readonly TestPhilipsHue _bridge = new();
    private bool _hasReceived;

    private readonly PhilipsHueDeviceProvider _provider;
    public override IRGBDeviceProvider Provider => _provider;
    public override bool CanChangeLeds => true;

    // The streaming is stopped and the session closed
    public override bool IsReleased => !_bridge.Configuration.IsActive && (_bridge.OpenSessions == 0);

    #endregion

    #region Constructors

    public PhilipsHueFixture()
    {
        _provider = new PhilipsHueDeviceProvider(new PhilipsHueDeviceProviderOptions
                                                 {
                                                     BridgeDefinitions = [new PhilipsHueBridgeDefinition(_bridge.Address, _bridge.ApplicationKey, _bridge.ClientKey)],
                                                     RequestTimeout = TimeSpan.FromSeconds(2),
                                                     TimeProvider = _time,
                                                     Watch = { PollInterval = TimeSpan.FromSeconds(2), Debounce = TimeSpan.Zero },
                                                     SessionRetry = { Enabled = false },
                                                     TrustedRoots = TestHueCertificates.Roots
                                                 });
    }

    #endregion

    #region Methods

    protected override void Step() => _time.Advance(TimeSpan.FromSeconds(1));

    public override Task UnplugAsync() => _bridge.UnplugAsync();

    public override Task PlugAsync()
    {
        _bridge.Plug();
        return Task.CompletedTask;
    }

    public override Task ChangeLedsAsync()
    {
        _bridge.Change(x => x.Configuration.Channels.Add(new TestChannel(3, 0, 0)));
        return Task.CompletedTask;
    }

    public override void ClearReceived()
    {
        _bridge.ReceiveAvailable();
        _hasReceived = false;
    }

    public override bool HasReceived(IRGBDevice device)
    {
        // One message with all channels red
        _hasReceived |= _bridge.ReceiveAvailable().Any(x => (TestPhilipsHue.ChannelsOf(x).Length == device.Leds.Count) && TestPhilipsHue.IsAll(x, ushort.MaxValue, 0, 0));
        return _hasReceived;
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _bridge.DisposeAsync();
    }

    #endregion
}
