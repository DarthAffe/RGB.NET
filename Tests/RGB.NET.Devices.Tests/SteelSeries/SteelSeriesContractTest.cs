using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.SteelSeries;
using RGB.NET.Devices.Tests.Contract;

namespace RGB.NET.Devices.Tests.SteelSeries;

[TestClass]
public class SteelSeriesContractTest : ProviderContractTest
{
    private protected override ProviderFixture CreateFixture() => new SteelSeriesFixture();
}

/// <summary>
/// An Apex 7 driven through GameSense. Unplugging removes it from the device list, losing the session makes SteelSeries GG unreachable for a moment.
/// </summary>
internal sealed class SteelSeriesFixture : ProviderFixture
{
    #region Properties & Fields

    private readonly FakeTimeProvider _time = new();
    private readonly TestHidDeviceList _devices = new();
    private readonly TestHidDevice _apex7 = new(SteelSeriesDeviceDefinitions.VENDOR_ID, 0x1612);
    private readonly TestGameSense _gameSense = new();
    private readonly string _coreProps = TestGameSense.WriteCoreProps();
    private readonly SteelSeriesDeviceProvider _provider;
    private int _seenRequests;

    public override IRGBDeviceProvider Provider => _provider;
    public override bool CanLoseSession => true;
    public override bool CanChangeLeds => true;
    public override bool IsReleased => _gameSense.Requests.Any(x => x.Uri.AbsolutePath == "/stop_game");

    #endregion

    #region Constructors

    public SteelSeriesFixture()
    {
        _devices.Add(_apex7);
        _provider = new SteelSeriesDeviceProvider(new SteelSeriesDeviceProviderOptions
                                                  {
                                                      CorePropsPath = _coreProps,
                                                      TimeProvider = _time,
                                                      Watch = { Debounce = TimeSpan.Zero }
                                                  }, null, _gameSense);
    }

    #endregion

    #region Methods

    // the watcher waits until the device list is quiet, the heartbeat comes every 5 seconds
    protected override void Step() => _time.Advance(TimeSpan.FromSeconds(1));

    public override Task UnplugAsync()
    {
        _devices.Remove(_apex7);
        return Task.CompletedTask;
    }

    public override Task PlugAsync()
    {
        _devices.Add(_apex7);
        return Task.CompletedTask;
    }

    public override async Task LoseSessionAsync()
    {
        _gameSense.Failure = new HttpRequestException("SteelSeries GG isn't running.");
        await WaitUntilAsync(() => Provider.State != ProviderState.Ready, "the session is lost");
        _gameSense.Failure = null;
    }

    // the TKL uses the same device type, so it gets the same id
    public override Task ChangeLedsAsync()
    {
        _devices.Remove(_apex7);
        _devices.Add(new TestHidDevice(SteelSeriesDeviceDefinitions.VENDOR_ID, 0x1618));
        return Task.CompletedTask;
    }

    public override void ClearReceived() => _seenRequests = _gameSense.Requests.Length;

    public override bool HasReceived(IRGBDevice device)
        => _gameSense.Requests.Skip(_seenRequests).Any(x => (x.Uri.AbsolutePath == "/game_event") && HasColor(x.Body, device.Leds.Count));

    private static bool HasColor(string body, int ledCount)
    {
        using JsonDocument document = JsonDocument.Parse(body);
        JsonElement colors = document.RootElement.GetProperty("data").GetProperty("colors");
        return (colors.GetArrayLength() == ledCount) && colors.EnumerateArray().All(x => x.EnumerateArray().Select(c => c.GetInt32()).SequenceEqual([255, 0, 0]));
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        _devices.Dispose();
        File.Delete(_coreProps);
    }

    #endregion
}
