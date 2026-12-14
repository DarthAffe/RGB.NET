using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.DDP;
using RGB.NET.Devices.Tests.Contract;

namespace RGB.NET.Devices.Tests.DDP;

[TestClass]
public class DdpContractTest : ProviderContractTest
{
    private protected override ProviderFixture CreateFixture() => new DdpFixture();
}

/// <summary>
/// A strip of three LEDs, found by the host name of its receiver.
/// Receivers do not answer, so the provider only notices a host name that stops resolving. The name resolution of the machine cannot be made to do that, so the device cannot be unplugged.
/// </summary>
internal sealed class DdpFixture : ProviderFixture
{
    #region Constants

    private const string HOSTNAME = "localhost";

    #endregion

    #region Properties & Fields

    private readonly FakeTimeProvider _time = new();
    private readonly TestDdpReceiver _receiver = new();
    private bool _hasReceived;

    private readonly DdpDeviceProvider _provider;
    public override IRGBDeviceProvider Provider => _provider;
    public override bool CanUnplug => false;

    // Nothing is held open
    public override bool IsReleased => true;

    #endregion

    #region Constructors

    public DdpFixture()
    {
        _provider = new DdpDeviceProvider(new DdpDeviceProviderOptions
                                          {
                                              DeviceDefinitions = [new DdpDeviceDefinition(HOSTNAME, 3) { Port = _receiver.Port }],
                                              TimeProvider = _time,
                                              Watch = { PollInterval = TimeSpan.FromSeconds(2), Debounce = TimeSpan.Zero },
                                              SessionRetry = { Enabled = false }
                                          });
    }

    #endregion

    #region Methods

    protected override void Step() => _time.Advance(TimeSpan.FromSeconds(1));

    public override void ClearReceived()
    {
        _receiver.ReceiveAvailable();
        _hasReceived = false;
    }

    public override bool HasReceived(IRGBDevice device)
    {
        _hasReceived |= _receiver.ReceiveAvailable().Any(x => (TestDdpReceiver.LedCount(x) == device.Leds.Count) && TestDdpReceiver.IsAll(x, 255, 0, 0));
        return _hasReceived;
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        _receiver.Dispose();
    }

    #endregion
}
