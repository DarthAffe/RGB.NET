using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.PlayStation;
using RGB.NET.Devices.Tests.Contract;

namespace RGB.NET.Devices.Tests.PlayStation;

[TestClass]
public class PlayStationContractTest : ProviderContractTest
{
    private protected override ProviderFixture CreateFixture() => new PlayStationFixture();
}

/// <summary>
/// A DualSense connected by USB. Unplugging removes it from the device list, its streams fail from then on.
/// </summary>
internal sealed class PlayStationFixture : ProviderFixture
{
    #region Properties & Fields

    private readonly FakeTimeProvider _time = new();
    private readonly TestHidDeviceList _devices = new();
    private readonly TestPlayStationController _controller = new(TestPlayStationController.DUALSENSE, @"\\?\hid#vid_054c&pid_0ce6#test", TestPlayStationController.DUALSENSE_USB);
    private int _seenReports;

    private readonly PlayStationDeviceProvider _provider;
    public override IRGBDeviceProvider Provider => _provider;
    public override bool IsReleased => _controller.OpenStreams == 0;

    #endregion

    #region Constructors

    public PlayStationFixture()
    {
        _devices.Add(_controller);
        _provider = new PlayStationDeviceProvider(new PlayStationDeviceProviderOptions
                                                  {
                                                      TimeProvider = _time,
                                                      MinUpdateInterval = TimeSpan.Zero,
                                                      Watch = { Debounce = TimeSpan.Zero },
                                                      SessionRetry = { Enabled = false }
                                                  });
    }

    #endregion

    #region Methods

    // The watcher waits until the device list is quiet
    protected override void Step() => _time.Advance(TimeSpan.FromSeconds(1));

    public override Task UnplugAsync()
    {
        _controller.IsPluggedIn = false;
        _devices.Remove(_controller);
        return Task.CompletedTask;
    }

    public override Task PlugAsync()
    {
        _controller.IsPluggedIn = true;
        _devices.Add(_controller);
        return Task.CompletedTask;
    }

    public override void ClearReceived() => _seenReports = _controller.Reports.Length;

    // The lightbar red and all player LEDs on
    public override bool HasReceived(IRGBDevice device)
        => _controller.Reports.Skip(_seenReports).Any(x => (x[0] == 0x02) && (x[44] == 0x1F) && x[45..48].SequenceEqual(new byte[] { 255, 0, 0 }));

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        _devices.Dispose();
    }

    #endregion
}
