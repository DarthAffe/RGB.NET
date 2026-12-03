using System.Collections.Concurrent;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;

namespace RGB.NET.Devices.Tests.Contract;

/// <summary>
/// The behavior every provider shares. A provider's test class derives from it and creates its <see cref="ProviderFixture"/>.
/// </summary>
public abstract class ProviderContractTest
{
    #region Methods

    private protected abstract ProviderFixture CreateFixture();

    private static async Task<IRGBDevice> StartAsync(ProviderFixture fixture)
    {
        await fixture.Surface.AddProviderAsync(fixture.Provider);
        IRGBDevice device = fixture.Provider.Devices.Single();

        device.Submit([.. Enumerable.Repeat(ProviderFixture.COLOR, device.Leds.Count)]);
        fixture.Surface.Update();
        await fixture.WaitUntilAsync(() => fixture.HasReceived(device), "the colors are received");

        return device;
    }

    private static async Task UnplugAsync(ProviderFixture fixture, IRGBDevice device)
    {
        if (!fixture.CanUnplug) Assert.Inconclusive("The device cannot be unplugged.");

        await fixture.UnplugAsync();
        await fixture.WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Disconnected, "the device is disconnected");
    }

    #endregion

    #region Tests

    [TestMethod]
    public async Task TheDeviceIsLoadedAndWritten()
    {
        await using ProviderFixture fixture = CreateFixture();

        IRGBDevice device = await StartAsync(fixture);

        Assert.AreEqual(ProviderState.Ready, fixture.Provider.State);
        Assert.AreSame(fixture.Provider, device.Provider);
        Assert.AreEqual(DeviceConnectionState.Connected, device.ConnectionState);
        Assert.IsNotEmpty(device.Leds);
    }

    [TestMethod]
    public async Task AnUnpluggedDeviceIsDisconnectedAndKept()
    {
        await using ProviderFixture fixture = CreateFixture();
        IRGBDevice device = await StartAsync(fixture);

        await UnplugAsync(fixture, device);

        Assert.AreSame(device, fixture.Provider.Devices.Single());
        Assert.AreEqual(ProviderState.Ready, fixture.Provider.State);
    }

    [TestMethod]
    public async Task AReturningDeviceIsRebound()
    {
        await using ProviderFixture fixture = CreateFixture();
        if (!fixture.CanReplug) Assert.Inconclusive("The provider does not find devices plugged in during a session.");

        IRGBDevice device = await StartAsync(fixture);
        await UnplugAsync(fixture, device);

        await fixture.PlugAsync();
        await fixture.WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Connected, "the device is connected again");

        Assert.AreSame(device, fixture.Provider.Devices.Single());
    }

    [TestMethod]
    public async Task AReboundDeviceIsSentAgain()
    {
        await using ProviderFixture fixture = CreateFixture();
        if (!fixture.CanReplug) Assert.Inconclusive("The provider does not find devices plugged in during a session.");

        IRGBDevice device = await StartAsync(fixture);
        await UnplugAsync(fixture, device);

        // The colors do not change, the hardware lost them
        fixture.ClearReceived();
        await fixture.PlugAsync();
        await fixture.WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Connected, "the device is connected again");

        fixture.Surface.Update();
        await fixture.WaitUntilAsync(() => fixture.HasReceived(device), "the colors are received again");
    }

    [TestMethod]
    public async Task ALostSessionIsConnectedAgain()
    {
        await using ProviderFixture fixture = CreateFixture();
        if (!fixture.CanLoseSession) Assert.Inconclusive("The provider has no session that can be lost.");

        ConcurrentQueue<ProviderState> states = new();
        fixture.Provider.StateChanged += (_, args) => states.Enqueue(args.NewState);
        IRGBDevice device = await StartAsync(fixture);

        fixture.ClearReceived();
        await fixture.LoseSessionAsync();
        await fixture.WaitUntilAsync(() => states.Contains(ProviderState.Lost) && (fixture.Provider.State == ProviderState.Ready) && (device.ConnectionState == DeviceConnectionState.Connected),
                                     "the session is connected again");

        Assert.AreSame(device, fixture.Provider.Devices.Single());

        fixture.Surface.Update();
        await fixture.WaitUntilAsync(() => fixture.HasReceived(device), "the colors are received again");
    }

    [TestMethod]
    public async Task ADeviceWithOtherLedsIsReplaced()
    {
        await using ProviderFixture fixture = CreateFixture();
        if (!fixture.CanChangeLeds) Assert.Inconclusive("The LEDs of the device cannot change.");

        IRGBDevice device = await StartAsync(fixture);

        await fixture.ChangeLedsAsync();
        await fixture.WaitUntilAsync(() => fixture.Provider.Devices is [{ } replaced] && (replaced != device), "the device is replaced");

        IRGBDevice replacement = fixture.Provider.Devices.Single();
        Assert.AreEqual(device.Id, replacement.Id);
        Assert.AreNotEqual(device.Leds.Count, replacement.Leds.Count);
        Assert.AreEqual(DeviceConnectionState.Connected, replacement.ConnectionState);
        Assert.AreEqual(DeviceConnectionState.Removed, device.ConnectionState);
    }

    [TestMethod]
    public async Task DisposingRemovesTheDeviceAndReleasesTheHardware()
    {
        await using ProviderFixture fixture = CreateFixture();
        IRGBDevice device = await StartAsync(fixture);

        await fixture.Provider.DisposeAsync();

        Assert.IsEmpty(fixture.Provider.Devices);
        Assert.AreEqual(DeviceConnectionState.Removed, device.ConnectionState);
        await fixture.WaitUntilAsync(() => fixture.IsReleased, "the hardware is released");
    }

    #endregion
}
