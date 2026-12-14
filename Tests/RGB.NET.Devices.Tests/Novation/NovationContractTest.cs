using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.Novation;
using RGB.NET.Devices.Tests.Contract;

namespace RGB.NET.Devices.Tests.Novation;

[TestClass]
public class NovationContractTest : ProviderContractTest
{
    private protected override ProviderFixture CreateFixture() => new NovationFixture();
}

/// <summary>
/// A Launchpad MK2. Unplugging removes its MIDI port, which is noticed by the poll or a failed write.
/// </summary>
internal sealed class NovationFixture : ProviderFixture
{
    #region Constants

    private const string MK2_PATH = @"\\?\usb#vid_1235&pid_0069&mi_00#7&1&0&0000#{6994ad04-93ef-11d0-a3cc-00a0c9223196}\global";

    // The closest color of the palette to red
    private const byte RED_VELOCITY = 5;

    #endregion

    #region Properties & Fields

    private readonly FakeTimeProvider _time = new();
    private readonly TestMidiPorts _ports = new();
    private readonly TestMidiPort _mk2;

    private readonly NovationDeviceProvider _provider;
    public override IRGBDeviceProvider Provider => _provider;
    public override bool IsReleased => !_mk2.IsOpen;

    #endregion

    #region Constructors

    public NovationFixture()
    {
        _mk2 = _ports.Add("Launchpad MK2", MK2_PATH);
        _provider = new NovationDeviceProvider(new NovationDeviceProviderOptions
                                               {
                                                   TimeProvider = _time,
                                                   Watch = { PollInterval = TimeSpan.FromSeconds(2), Debounce = TimeSpan.Zero },
                                                   SessionRetry = { Enabled = false }
                                               }, null, _ports);
    }

    #endregion

    #region Methods

    protected override void Step() => _time.Advance(TimeSpan.FromSeconds(1));

    public override Task UnplugAsync()
    {
        _mk2.IsPluggedIn = false;
        return Task.CompletedTask;
    }

    // Another MIDI device moves the port to another index
    public override Task PlugAsync()
    {
        _ports.Add("Some Synth", index: 0);
        _mk2.IsPluggedIn = true;
        return Task.CompletedTask;
    }

    public override void ClearReceived() => _mk2.ClearMessages();

    public override bool HasReceived(IRGBDevice device)
    {
        Dictionary<(byte status, byte number), byte> velocities = _mk2.GetVelocities();
        return (velocities.Count == device.Leds.Count) && velocities.Values.All(x => x == RED_VELOCITY);
    }

    #endregion
}
