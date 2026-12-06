using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.OpenRGB;
using RGB.NET.Devices.Tests.Contract;

namespace RGB.NET.Devices.Tests.OpenRGB;

[TestClass]
public class OpenRGBContractTest : ProviderContractTest
{
    private protected override ProviderFixture CreateFixture() => new OpenRGBFixture();
}

/// <summary>
/// A server with one keyboard. Unplugging removes it from the device list of the server, losing the session drops the connection.
/// </summary>
internal sealed class OpenRGBFixture : ProviderFixture
{
    #region Properties & Fields

    private readonly TestOpenRGBServer _server = new() { Controllers = [Keyboard(3)] };
    private int _seenPackets;

    private readonly OpenRGBDeviceProvider _provider;
    public override IRGBDeviceProvider Provider => _provider;
    public override bool CanLoseSession => true;
    public override bool CanChangeLeds => true;
    public override bool IsReleased => _server.OpenConnectionCount == 0;

    #endregion

    #region Constructors

    public OpenRGBFixture()
    {
        _provider = new OpenRGBDeviceProvider(new OpenRGBDeviceProviderOptions
                                              {
                                                  Servers = [new OpenRGBServerDefinition("127.0.0.1", _server.Port)],
                                                  SessionRetry = { InitialDelay = TimeSpan.FromMilliseconds(50), MaxDelay = TimeSpan.FromMilliseconds(50) },
                                                  Watch = { Debounce = TimeSpan.Zero }
                                              });
    }

    #endregion

    #region Methods

    private static TestController Keyboard(int ledCount) => TestController.Create(5, "Vendor Keyboard", "HID: /dev/hidraw1", "KB1", true, new TestZone("Keys", ledCount));

    public override Task UnplugAsync()
    {
        _server.Controllers = [];
        return _server.SendDeviceListUpdatedAsync();
    }

    public override Task PlugAsync()
    {
        _server.Controllers = [Keyboard(3)];
        return _server.SendDeviceListUpdatedAsync();
    }

    public override Task LoseSessionAsync()
    {
        _server.DropConnections();
        return Task.CompletedTask;
    }

    public override Task ChangeLedsAsync()
    {
        _server.Controllers = [Keyboard(5)];
        return _server.SendDeviceListUpdatedAsync();
    }

    public override void ClearReceived() => _seenPackets = _server.Packets.Count();

    public override bool HasReceived(IRGBDevice device)
        => _server.Packets.Skip(_seenPackets)
                  .Any(x => (x.Command == TestOpenRGBServer.UPDATE_LEDS) && (BitConverter.ToUInt16(x.Data, 4) == device.Leds.Count)
                         && Enumerable.Range(0, device.Leds.Count).All(i => x.GetColor(i) is [255, 0, 0, 0]));

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _server.DisposeAsync();
    }

    #endregion
}
