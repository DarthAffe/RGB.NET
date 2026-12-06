using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.DynamicLighting;
using RGB.NET.Devices.Tests.Contract;

namespace RGB.NET.Devices.Tests.DynamicLighting;

[TestClass]
[OSCondition(OperatingSystems.Windows)]
public class DynamicLightingContractTest : ProviderContractTest
{
    private protected override ProviderFixture CreateFixture() => new DynamicLightingFixture();
}

/// <summary>
/// A proxy with one keyboard. Unplugging removes it from the proxy, plugging it in again gives it a new handle, losing the session closes the pipe.
/// </summary>
internal sealed class DynamicLightingFixture : ProviderFixture
{
    #region Properties & Fields

    private readonly TestDynamicLightingProxy _proxy = new();
    private volatile int _handle;
    private int _seenLines;

    private readonly DynamicLightingDeviceProvider _provider;
    public override IRGBDeviceProvider Provider => _provider;
    public override bool CanLoseSession => true;
    public override bool CanChangeLeds => true;
    public override bool IsReleased => _proxy.OpenSessionCount == 0;

    #endregion

    #region Constructors

    public DynamicLightingFixture()
    {
        _handle = _proxy.PlugAsync(Keyboard(3)).GetAwaiter().GetResult();
        _provider = new DynamicLightingDeviceProvider(new DynamicLightingDeviceProviderOptions
                                                      {
                                                          PipeName = _proxy.PipeName,
                                                          SessionRetry = { InitialDelay = TimeSpan.FromMilliseconds(50), MaxDelay = TimeSpan.FromMilliseconds(50) },
                                                          Watch = { Debounce = TimeSpan.Zero }
                                                      });
    }

    #endregion

    #region Methods

    private static TestLampArray Keyboard(int lampCount)
        => new("\\\\?\\HID#VID_1209&PID_0001#1", "Test Keyboard", "keyboard", [.. Enumerable.Range(0, lampCount).Select(i => new TestLamp(10 + (i * 19), 10, 0x04 + i))]);

    public override Task UnplugAsync() => _proxy.UnplugAsync(_handle);

    public override async Task PlugAsync() => _handle = await _proxy.PlugAsync(Keyboard(3));

    public override Task LoseSessionAsync()
    {
        _proxy.DropSessions();
        return Task.CompletedTask;
    }

    public override async Task ChangeLedsAsync()
    {
        await _proxy.UnplugAsync(_handle);
        _handle = await _proxy.PlugAsync(Keyboard(5));
    }

    public override void ClearReceived() => _seenLines = _proxy.Received.Count;

    public override bool HasReceived(IRGBDevice device)
        => _proxy.GetColors(_handle, _seenLines).Any(x => x == string.Concat(Enumerable.Repeat("FF0000", device.Leds.Count)));

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _proxy.DisposeAsync();
    }

    #endregion
}
