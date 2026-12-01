using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.Tests.Contract;
using RGB.NET.Devices.Wooting;
using WootingRgbSdk;

namespace RGB.NET.Devices.Tests.Wooting;

[TestClass]
public class WootingGrpcContractTest : ProviderContractTest
{
    private protected override ProviderFixture CreateFixture() => new WootingGrpcFixture();
}

/// <summary>
/// The service with one keyboard. Unplugging removes it from the devices of the service, losing the session restarts the service, which gives the keyboard another id.
/// </summary>
internal sealed class WootingGrpcFixture : ProviderFixture
{
    #region Constants

    private const string SERIAL = "SERIAL1";

    #endregion

    #region Properties & Fields

    private readonly TestWootingService _service = new();
    private readonly WootingGrpcDeviceProvider _provider;
    private ulong _id = 1;
    private int _seenCalls;

    public override IRGBDeviceProvider Provider => _provider;
    public override bool CanLoseSession => true;
    public override bool CanChangeLeds => true;
    public override bool IsReleased => _service.Calls.Any(x => (x.Method == "Close") && (x.Id == _id));

    #endregion

    #region Constructors

    public WootingGrpcFixture()
    {
        _service.SetDevices(TestWootingService.Device(_id, SERIAL));
        _provider = new WootingGrpcDeviceProvider(new WootingGrpcDeviceProviderOptions
                                                  {
                                                      Address = _service.Address,
                                                      SessionRetry = { InitialDelay = TimeSpan.FromMilliseconds(50), MaxDelay = TimeSpan.FromMilliseconds(50) },
                                                      Watch = { Debounce = TimeSpan.Zero, PollInterval = TimeSpan.FromMilliseconds(50) }
                                                  });
    }

    #endregion

    #region Methods

    public override Task UnplugAsync()
    {
        _service.SetDevices();
        return Task.CompletedTask;
    }

    public override Task PlugAsync()
    {
        _service.SetDevices(TestWootingService.Device(_id, SERIAL));
        return Task.CompletedTask;
    }

    public override async Task LoseSessionAsync()
    {
        await _service.StopAsync();
        await WaitUntilAsync(() => Provider.State != ProviderState.Ready, "the session is lost");

        _id = 5;
        _service.SetDevices(TestWootingService.Device(_id, SERIAL));
        _service.Start();
    }

    public override Task ChangeLedsAsync()
    {
        _service.SetDevices(TestWootingService.Device(_id, SERIAL, RgbDeviceType.SixtyPercent, "Wooting 60HE"));
        return Task.CompletedTask;
    }

    public override void ClearReceived() => _seenCalls = _service.Calls.Count;

    // escape is at the start of the matrix, sent as RGBA
    public override bool HasReceived(IRGBDevice device)
        => _service.Calls.Skip(_seenCalls).Any(x => (x.Method == "SetColors") && (x.Id == _id) && x.Colors is [255, 0, 0, 0, ..]);

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _service.DisposeAsync();
    }

    #endregion
}
