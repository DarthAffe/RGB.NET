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
/// A WLED strip with three LEDs. Unplugging makes it stop answering the poll.
/// </summary>
internal sealed class WledFixture : ProviderFixture
{
    #region Constants

    private const string ADDRESS = "127.0.0.1";

    #endregion

    #region Properties & Fields

    private readonly FakeTimeProvider _time = new();
    private readonly TestWled _wled = new();
    private readonly TestWledNetwork _network = new();
    private readonly WledDeviceProvider _provider;
    private bool _hasReceived;

    public override IRGBDeviceProvider Provider => _provider;
    public override bool CanChangeLeds => true;

    // nothing is held open
    public override bool IsReleased => true;

    #endregion

    #region Constructors

    public WledFixture()
    {
        _network.Devices[ADDRESS] = _wled;
        _provider = new WledDeviceProvider(new WledDeviceProviderOptions
                                           {
                                               DeviceDefinitions = [new WledDeviceDefinition(ADDRESS)],
                                               TimeProvider = _time,
                                               Watch = { PollInterval = TimeSpan.FromSeconds(2), Debounce = TimeSpan.Zero },
                                               SessionRetry = { Enabled = false }
                                           }, null, _network);
    }

    #endregion

    #region Methods

    protected override void Step() => _time.Advance(TimeSpan.FromSeconds(1));

    public override Task UnplugAsync()
    {
        _wled.IsReachable = false;
        return Task.CompletedTask;
    }

    public override Task PlugAsync()
    {
        _wled.IsReachable = true;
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
        // DRGB: protocol, timeout and the colors
        _hasReceived |= _wled.ReceiveAvailable().Any(x => (x.Length == (2 + (device.Leds.Count * 3))) && (x[0] == 2) && x.Skip(2).Chunk(3).All(c => c is [255, 0, 0]));
        return _hasReceived;
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        _wled.Dispose();
        _network.Dispose();
    }

    #endregion
}
