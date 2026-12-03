using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.Tests.Contract;
using RGB.NET.Devices.WS281X;
using RGB.NET.Devices.WS281X.Arduino;

namespace RGB.NET.Devices.Tests.WS281X;

[TestClass]
public class WS281XContractTest : ProviderContractTest
{
    private protected override ProviderFixture CreateFixture() => new WS281XFixture();
}

/// <summary>
/// An Arduino with one stripe, running the protocol core of the sketch. Unplugging it is noticed by the heartbeat, plugging it in by the change of the devices.
/// </summary>
internal sealed class WS281XFixture : ProviderFixture
{
    #region Constants

    private const string PORT = "COM3";

    #endregion

    #region Properties & Fields

    private readonly FakeTimeProvider _time = new();
    private readonly TestHidDeviceList _devices = new();
    private readonly TestArduino _arduino = new(3);
    private int _seenShows;

    private readonly WS281XDeviceProvider _provider;
    public override IRGBDeviceProvider Provider => _provider;
    public override bool CanChangeLeds => true;
    public override bool IsReleased => !_arduino.IsOpen;

    #endregion

    #region Constructors

    public WS281XFixture()
    {
        TestSerialPorts ports = new();
        ports.Devices[PORT] = _arduino;

        _provider = new WS281XDeviceProvider(new WS281XDeviceProviderOptions
                                             {
                                                 DeviceDefinitions = [new ArduinoWS281XDeviceDefinition(PORT)],
                                                 ConnectTimeout = TimeSpan.FromMilliseconds(500),
                                                 RequestTimeout = TimeSpan.FromMilliseconds(500),
                                                 TimeProvider = _time,
                                                 Watch = { Debounce = TimeSpan.Zero },
                                                 SessionRetry = { Enabled = false }
                                             }, null, ports.Open);
    }

    #endregion

    #region Methods

    protected override void Step() => _time.Advance(TimeSpan.FromSeconds(1));

    public override Task UnplugAsync()
    {
        _arduino.IsPluggedIn = false;
        _devices.RaiseChanged();
        return Task.CompletedTask;
    }

    public override Task PlugAsync()
    {
        _arduino.IsPluggedIn = true;
        _devices.RaiseChanged();
        return Task.CompletedTask;
    }

    // The sketch is changed while it is unplugged
    public override async Task ChangeLedsAsync()
    {
        IRGBDevice device = Provider.Devices.Single();
        await UnplugAsync();
        await WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Disconnected, "the device is disconnected");

        _arduino.LedCounts = [5];
        await PlugAsync();
    }

    public override void ClearReceived() => _seenShows = _arduino.Shows.Length;

    public override bool HasReceived(IRGBDevice device)
        => _arduino.Shows.Skip(_seenShows).Any(show => (show[0].Length == (device.Leds.Count * 3)) && show[0].Chunk(3).All(x => x is [255, 0, 0]));

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        _devices.Dispose();
        _arduino.Dispose();
    }

    #endregion
}
