using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.PicoPi;
using RGB.NET.Devices.Tests.Contract;

namespace RGB.NET.Devices.Tests.PicoPi;

[TestClass]
public class PicoPiContractTest : ProviderContractTest
{
    private protected override ProviderFixture CreateFixture() => new PicoPiFixture();
}

/// <summary>
/// A Pico with one channel, written through HID. Unplugging removes it from the device list, its streams fail from then on.
/// </summary>
internal sealed class PicoPiFixture : ProviderFixture
{
    #region Properties & Fields

    private readonly FakeTimeProvider _time = new();
    private readonly TestHidDeviceList _devices = new();
    private readonly TestPico _pico = new(@"\\?\hid#vid_1209&pid_2812#pico", [0xE6, 0x60, 0x58, 0x38, 0x83, 0x3A, 0x2B, 0x2F], (3, 2));
    private readonly PicoPiDeviceProvider _provider;
    private int _seenShows;

    public override IRGBDeviceProvider Provider => _provider;
    public override bool CanChangeLeds => true;
    public override bool IsReleased => _pico.OpenStreams == 0;

    #endregion

    #region Constructors

    public PicoPiFixture()
    {
        _devices.Add(_pico);
        _provider = new PicoPiDeviceProvider(new PicoPiDeviceProviderOptions
                                             {
                                                 UpdateMode = UpdateMode.HID,
                                                 TimeProvider = _time,
                                                 Watch = { Debounce = TimeSpan.Zero },
                                                 SessionRetry = { Enabled = false }
                                             });
    }

    #endregion

    #region Methods

    // the watcher waits until the device list is quiet
    protected override void Step() => _time.Advance(TimeSpan.FromSeconds(1));

    public override Task UnplugAsync()
    {
        _pico.IsPluggedIn = false;
        _devices.Remove(_pico);
        return Task.CompletedTask;
    }

    public override Task PlugAsync()
    {
        _pico.Restart();
        _devices.Add(_pico);
        return Task.CompletedTask;
    }

    // the channel is configured while it's unplugged
    public override async Task ChangeLedsAsync()
    {
        IRGBDevice device = Provider.Devices.Single();
        await UnplugAsync();
        await WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Disconnected, "the device is disconnected");

        _pico.Channels = [(5, 2)];
        await PlugAsync();
    }

    public override void ClearReceived() => _seenShows = _pico.Shows.Length;

    public override bool HasReceived(IRGBDevice device)
        => _pico.Shows.Skip(_seenShows).Any(x => (x.Channel == 1) && (x.Colors.Length == (device.Leds.Count * 3)) && x.Colors.Chunk(3).All(c => c is [255, 0, 0]));

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        _devices.Dispose();
    }

    #endregion
}
