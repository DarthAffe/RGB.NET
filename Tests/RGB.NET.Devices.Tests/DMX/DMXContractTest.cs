using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.DMX;
using RGB.NET.Devices.DMX.E131;
using RGB.NET.Devices.Tests.Contract;

namespace RGB.NET.Devices.Tests.DMX;

[TestClass]
public class DMXContractTest : ProviderContractTest
{
    private protected override ProviderFixture CreateFixture() => new DMXFixture();
}

/// <summary>
/// A receiver with two RGB-LEDs, found by its host name.
/// Receivers do not answer, so the provider only notices a host name that stops resolving. The name resolution of the machine cannot be made to do that, so the device cannot be unplugged.
/// </summary>
internal sealed class DMXFixture : ProviderFixture
{
    #region Constants

    private const string HOSTNAME = "localhost";

    #endregion

    #region Properties & Fields

    private readonly FakeTimeProvider _time = new();
    private readonly TestE131Receiver _receiver = new();
    private readonly DMXDeviceProvider _provider;
    private bool _hasReceived;
    private bool _isTerminated;

    public override IRGBDeviceProvider Provider => _provider;
    public override bool CanUnplug => false;

    // The universe is terminated
    public override bool IsReleased
    {
        get
        {
            _isTerminated |= _receiver.ReceiveAvailable().Any(TestE131Receiver.IsTerminated);
            return _isTerminated;
        }
    }

    #endregion

    #region Constructors

    public DMXFixture()
    {
        E131DMXDeviceDefinition definition = new(HOSTNAME) { Port = _receiver.Port };
        definition.AddLed(LedId.Custom1, 0, 1, 2);
        definition.AddLed(LedId.Custom2, 3, 4, 5);

        _provider = new DMXDeviceProvider(new DMXDeviceProviderOptions
                                          {
                                              DeviceDefinitions = [definition],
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
        _hasReceived |= _receiver.ReceiveAvailable().Any(x => !TestE131Receiver.IsTerminated(x) && Enumerable.Range(0, 6).All(c => TestE131Receiver.Channel(x, c) == (c % 3 == 0 ? 255 : 0)));
        return _hasReceived;
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        _receiver.Dispose();
    }

    #endregion
}
