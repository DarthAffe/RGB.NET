using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.Logitech;
using RGB.NET.Devices.Logitech.Native;
using RGB.NET.Devices.Tests.Contract;
using RGB.NET.HID;

namespace RGB.NET.Devices.Tests.Logitech;

[TestClass]
public class LogitechDeviceProviderTest
{
    #region Helper

    private static LogitechDeviceDescriptor Descriptor(int productId)
    {
        Assert.IsTrue(LogitechDeviceDefinitions.Default.TryGet(LogitechDeviceDefinitions.VENDOR_ID, productId, out HidDeviceDefinition<LogitechDeviceData> definition));
        return new LogitechDeviceDescriptor("Logitech", definition);
    }

    private static LogitechDeviceProviderOptions WithDevice(LogitechDeviceData data)
        => new() { DeviceDefinitions = LogitechDeviceDefinitions.Default.With([new(LogitechDeviceDefinitions.VENDOR_ID, 0xFFFF, RGBDeviceType.Unknown, "Broken", data)]) };

    private static string[] ConnectedModels(LogitechFixture fixture)
        => [.. fixture.Provider.Devices.Where(x => x.ConnectionState == DeviceConnectionState.Connected).Select(x => x.DeviceInfo.Model).Order()];

    private static bool HasColors(LogitechFixture fixture, int productId)
        => productId switch
        {
            0xC32B => fixture.Sdk.GetKey(LogitechLedId.ESC) == (100, 0, 0),
            0xC228 => fixture.Sdk.GetDevice(LogitechDeviceCaps.DeviceRGB) == (100, 0, 0),
            _ => fixture.Sdk.CountZones(LogitechDeviceType.Keyboard, (100, 0, 0)) == 5
        };

    #endregion

    #region Tests

    [TestMethod]
    public async Task TheWirelessDevicesOfAReceiverAreLoaded()
    {
        await using LogitechFixture fixture = new();
        fixture.Devices.Add(new TestLightspeedReceiver(0xC539, 0x4079));

        await fixture.Surface.AddProviderAsync(fixture.Provider);

        CollectionAssert.AreEqual(new[] { "G Pro Wireless", "G213" }, ConnectedModels(fixture));
    }

    [TestMethod]
    public async Task TheReceiverIsOnlyAskedAgainAfterItWasPluggedIn()
    {
        await using LogitechFixture fixture = new();
        TestLightspeedReceiver receiver = new(0xC539, 0x4079);
        fixture.Devices.Add(receiver);
        await fixture.Surface.AddProviderAsync(fixture.Provider);

        // Another device was plugged in, the receiver is not bothered
        fixture.Devices.Add(new TestHidDevice(LogitechDeviceDefinitions.VENDOR_ID, 0xC32B));
        await fixture.WaitUntilAsync(() => ConnectedModels(fixture).Contains("G910"), "the G910 is loaded");
        Assert.AreEqual(1, receiver.OpenCount);

        fixture.Devices.Remove(receiver);
        await fixture.WaitUntilAsync(() => !ConnectedModels(fixture).Contains("G Pro Wireless"), "the wireless device is disconnected");

        // A device switched on while the receiver was unplugged is found once it is back
        receiver.WirelessProductIds = [0x4079, 0x405F];
        fixture.Devices.Add(receiver);
        await fixture.WaitUntilAsync(() => ConnectedModels(fixture).SequenceEqual(["G Pro Wireless", "G213", "G910", "POWERPLAY"]), "the wireless devices are connected");
        Assert.AreEqual(new UsbId(0x046D, 0x4079), fixture.Provider.Devices.Single(x => (x.ConnectionState == DeviceConnectionState.Connected) && (x.DeviceInfo.Model == "G Pro Wireless")).DeviceInfo.UsbId);
        Assert.AreEqual(2, receiver.OpenCount);
        Assert.AreEqual(0, receiver.OpenStreams);
    }

    [TestMethod]
    public async Task ARescanAsksTheReceiverAgain()
    {
        await using LogitechFixture fixture = new();
        TestLightspeedReceiver receiver = new(0xC539, 0x4079);
        fixture.Devices.Add(receiver);
        await fixture.Surface.AddProviderAsync(fixture.Provider);
        Assert.AreEqual(1, receiver.OpenCount);

        // A device switched on while the receiver stays plugged in
        receiver.WirelessProductIds = [0x4079, 0x405F];
        fixture.Provider.RequestRescan();

        await fixture.WaitUntilAsync(() => ConnectedModels(fixture).SequenceEqual(["G Pro Wireless", "G213", "POWERPLAY"]), "the new wireless device is connected");
        Assert.AreEqual(2, receiver.OpenCount);
        Assert.AreEqual(0, receiver.OpenStreams);
    }

    [TestMethod]
    [DataRow(0xC541)]
    [DataRow(0xC547)]
    public async Task AReceiverOnlyConnectedToAMouseIsNoKeyboard(int receiverProductId)
    {
        await using LogitechFixture fixture = new();
        fixture.Devices.Add(new TestHidDevice(LogitechDeviceDefinitions.VENDOR_ID, receiverProductId));
        fixture.Devices.Add(new TestLightspeedReceiver(receiverProductId, 0x407F));

        await fixture.Surface.AddProviderAsync(fixture.Provider);

        CollectionAssert.AreEqual(new[] { "G213", "G502 Lightspeed" }, ConnectedModels(fixture));
    }

    [TestMethod]
    [DataRow(new int[0], new[] { "G213", "G915 X TKL" }, DisplayName = "Switched off")]
    [DataRow(new[] { 0x1234 }, new[] { "G213", "G915 X TKL" }, DisplayName = "Unknown")]
    [DataRow(new[] { 0x407F, 0x1234 }, new[] { "G213", "G502 Lightspeed", "G915 X TKL" }, DisplayName = "Unknown next to a mouse")]
    [DataRow(new[] { 0x407C }, new[] { "G213", "G915" }, DisplayName = "Known")]
    public async Task TheKeyboardOfAReceiverIsLoaded(int[] wirelessProductIds, string[] expected)
    {
        await using LogitechFixture fixture = new();
        fixture.Devices.Add(new TestHidDevice(LogitechDeviceDefinitions.VENDOR_ID, 0xC547));
        fixture.Devices.Add(new TestLightspeedReceiver(0xC547, wirelessProductIds));

        await fixture.Surface.AddProviderAsync(fixture.Provider);

        CollectionAssert.AreEqual(expected, ConnectedModels(fixture));
    }

    [TestMethod]
    public async Task APowerplayStaysLoadedWithAMouse()
    {
        await using LogitechFixture fixture = new();
        fixture.Devices.Add(new TestHidDevice(LogitechDeviceDefinitions.VENDOR_ID, 0xC53A));
        fixture.Devices.Add(new TestLightspeedReceiver(0xC53A, 0x407F));

        await fixture.Surface.AddProviderAsync(fixture.Provider);

        CollectionAssert.AreEqual(new[] { "G213", "G502 Lightspeed", "POWERPLAY" }, ConnectedModels(fixture));
    }

    [TestMethod]
    public async Task AReceiverThatCannotBeOpenedIsAskedAgain()
    {
        await using LogitechFixture fixture = new();
        TestLightspeedReceiver receiver = new(0xC539, 0x4079) { IsPluggedIn = false };
        fixture.Devices.Add(receiver);
        await fixture.Surface.AddProviderAsync(fixture.Provider);
        CollectionAssert.AreEqual(new[] { "G213" }, ConnectedModels(fixture));

        // Nothing is plugged in or out, it can just be opened now
        receiver.IsPluggedIn = true;

        await fixture.WaitUntilAsync(() => ConnectedModels(fixture).SequenceEqual(["G Pro Wireless", "G213"]), "the wireless device is connected");
        Assert.AreEqual(0, receiver.OpenStreams);
    }

    [TestMethod]
    // Per key, per device and with zones
    [DataRow(0xC32B)]
    [DataRow(0xC228)]
    [DataRow(0xC336)]
    public async Task AClosedGHubIsNoticedWhileTheColorsDontChange(int productId)
    {
        await using LogitechFixture fixture = new();
        await fixture.UnplugAsync();
        fixture.Devices.Add(new TestHidDevice(LogitechDeviceDefinitions.VENDOR_ID, productId));
        await fixture.Surface.AddProviderAsync(fixture.Provider);
        IRGBDevice device = fixture.Provider.Devices.Single();
        device.Submit([.. Enumerable.Repeat(ProviderFixture.COLOR, device.Leds.Count)]);
        fixture.Surface.Update();
        await fixture.Provider.WaitForPendingWritesAsync();

        // Only the heartbeat writes from here on
        fixture.Sdk.IsRunning = false;
        await fixture.WaitUntilAsync(() => fixture.Provider.State != ProviderState.Ready, "the session is lost");
        fixture.ClearReceived();
        fixture.Sdk.IsRunning = true;

        await fixture.WaitUntilAsync(() => HasColors(fixture, productId), "the colors are received again");
        Assert.AreEqual(ProviderState.Ready, fixture.Provider.State);
    }

    [TestMethod]
    public async Task KeysZonesAndWholeDevicesAreWritten()
    {
        await using LogitechFixture fixture = new();
        fixture.Devices.Add(new TestHidDevice(LogitechDeviceDefinitions.VENDOR_ID, 0xC32B));
        fixture.Devices.Add(new TestHidDevice(LogitechDeviceDefinitions.VENDOR_ID, 0xC228));
        await fixture.Surface.AddProviderAsync(fixture.Provider);
        Assert.IsTrue(fixture.Sdk.IsSaved);

        foreach (IRGBDevice device in fixture.Provider.Devices)
            device.Submit([.. Enumerable.Repeat(ProviderFixture.COLOR, device.Leds.Count)]);
        fixture.Surface.Update();

        IRGBDevice g213 = fixture.Provider.Devices.Single(x => x.DeviceInfo.Model == "G213");
        await fixture.WaitUntilAsync(() => fixture.HasReceived(g213)
                                        && (fixture.Sdk.GetKey(LogitechLedId.ESC) == (100, 0, 0))
                                        && (fixture.Sdk.GetDevice(LogitechDeviceCaps.DeviceRGB) == (100, 0, 0)),
                                     "the colors are received");
        Assert.IsNull(fixture.Sdk.GetDevice(LogitechDeviceCaps.PerKeyRGB));
    }

    [TestMethod]
    public void DevicesOfAKindShareTheirId()
    {
        // G910 and G815
        Assert.AreEqual(Descriptor(0xC32B).Id, Descriptor(0xC33F).Id);
        // G203 and G502
        Assert.AreEqual(Descriptor(0xC084).Id, Descriptor(0xC332).Id);
        // G19 and G733
        Assert.AreEqual(Descriptor(0xC228).Id, Descriptor(0x0AB5).Id);

        // G213 and G502, both zones, but of another type
        Assert.AreNotEqual(Descriptor(0xC336).Id, Descriptor(0xC332).Id);
        // G502 and G633
        Assert.AreNotEqual(Descriptor(0xC332).Id, Descriptor(0x0A5C).Id);
        // G910 and G19
        Assert.AreNotEqual(Descriptor(0xC32B).Id, Descriptor(0xC228).Id);
    }

    [TestMethod]
    public void AMouseWithOtherZonesHasAnotherSignature()
    {
        LogitechDeviceDescriptor g203 = Descriptor(0xC084);
        LogitechDeviceDescriptor g502 = Descriptor(0xC332);
        LogitechDeviceDescriptor gProHero = Descriptor(0xC08C);

        Assert.IsNotNull(g203.LedSignature);
        Assert.AreNotEqual(g203.LedSignature, g502.LedSignature);
        // One zone as well, but the second one
        Assert.AreNotEqual(g203.LedSignature, gProHero.LedSignature);
        Assert.AreEqual(g502.LedSignature, Descriptor(0xC08B).LedSignature);
    }

    [TestMethod]
    public void TheZonesStartAtTheOffset()
    {
        LogitechZoneData gProHero = (LogitechZoneData)Descriptor(0xC08C).Data;

        CollectionAssert.AreEqual(new[] { LedId.Mouse2 }, gProHero.GetLedIds().ToArray());
        Assert.IsFalse(gProHero.IsZone(0));
        Assert.IsTrue(gProHero.IsZone(1));
        Assert.IsFalse(gProHero.IsZone(2));
    }

    [TestMethod]
    public void TheDeviceInfoTellsHowTheDeviceIsDriven()
    {
        LogitechRGBDeviceInfo perKey = new(Descriptor(0xC32B), "Logitech G910");
        LogitechRGBDeviceInfo zone = new(Descriptor(0xC08C), "Logitech G Pro Hero");
        LogitechRGBDeviceInfo perDevice = new(Descriptor(0xC24A), "Logitech G600");

        Assert.AreEqual(LogitechDeviceCaps.PerKeyRGB, perKey.DeviceCaps);
        Assert.AreEqual((LogitechDeviceCaps.DeviceRGB, 1, 1), (zone.DeviceCaps, zone.Zones, zone.ZoneOffset));
        Assert.AreEqual((LogitechDeviceCaps.DeviceRGB, 0, 0), (perDevice.DeviceCaps, perDevice.Zones, perDevice.ZoneOffset));
        Assert.AreEqual(RGBDeviceType.Mouse, perDevice.DeviceType);
        Assert.AreEqual("Logitech", perDevice.Manufacturer);
        Assert.AreEqual("G600", perDevice.Model);
        Assert.AreEqual(new UsbId(0x046D, 0xC24A), perDevice.UsbId);
    }

    [TestMethod]
    public void TheOptionsAreValid()
    {
        using LogitechDeviceProvider provider = new();

        Assert.AreEqual("Logitech", provider.Name);
        Assert.AreEqual(ProviderState.Stopped, provider.State);
    }

    [TestMethod]
    public void DefinitionsAreRequired()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new LogitechDeviceProvider(new LogitechDeviceProviderOptions { DeviceDefinitions = null! }));
        Assert.ThrowsExactly<ArgumentException>(() => new LogitechDeviceProvider(new LogitechDeviceProviderOptions { WirelessDeviceDefinitions = null! }));
        Assert.ThrowsExactly<ArgumentException>(() => new LogitechDeviceProvider(new LogitechDeviceProviderOptions { ReceiverProductIds = default }));
    }

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(1, -1)]
    [DataRow(33, 0)]
    [DataRow(2, 31)]
    public void ZonesNeedALedEach(int zones, int zoneOffset)
        => Assert.ThrowsExactly<ArgumentException>(() => new LogitechDeviceProvider(WithDevice(new LogitechZoneData(LedMappings.ZoneMouse, LogitechDeviceType.Mouse, zones, zoneOffset))));

    [TestMethod]
    public void SingleColorDevicesNeedExactlyOneLed()
    {
        LedMapping<int> twoLeds = new() { { LedId.Custom1, 0 }, { LedId.Custom2, 1 } };

        Assert.ThrowsExactly<ArgumentException>(() => new LogitechDeviceProvider(WithDevice(new LogitechPerDeviceData(twoLeds))));
        Assert.ThrowsExactly<ArgumentException>(() => new LogitechDeviceProvider(WithDevice(new LogitechPerDeviceData(LedMapping<int>.Empty))));
    }

    [TestMethod]
    public void MappingsAreRequired()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new LogitechDeviceProvider(WithDevice(new LogitechPerKeyData(null!))));
        Assert.ThrowsExactly<ArgumentException>(() => new LogitechDeviceProvider(WithDevice(new LogitechZoneData(null!, LogitechDeviceType.Mouse, 1))));
        Assert.ThrowsExactly<ArgumentException>(() => new LogitechDeviceProvider(WithDevice(new LogitechPerDeviceData(null!))));
        Assert.ThrowsExactly<ArgumentException>(() => new LogitechDeviceProvider(WithDevice(null!)));
    }

    [TestMethod]
    public void ACustomDeviceCanBeAdded()
    {
        using LogitechDeviceProvider provider = new(WithDevice(new LogitechZoneData(LedMappings.ZoneMouse, LogitechDeviceType.Mouse, 3)));

        Assert.AreEqual("Logitech", provider.Name);
    }

    [TestMethod]
    public void ColorsAreSentAsPercentages()
    {
        Assert.AreEqual(0, _LogitechGSDK.ToPercentage(0));
        Assert.AreEqual(100, _LogitechGSDK.ToPercentage(1));
        Assert.AreEqual(50, _LogitechGSDK.ToPercentage(Color.FromRgb(0x80, 0, 0).R));

        // The queue rounds to percentages, every step it hands over comes back exactly
        foreach (int percentage in Enumerable.Range(0, _LogitechGSDK.COLOR_RESOLUTION + 1))
            Assert.AreEqual(percentage, _LogitechGSDK.ToPercentage(percentage / (float)_LogitechGSDK.COLOR_RESOLUTION));
    }

    [TestMethod]
    public void TheDefaultsAreTheKnownDevices()
    {
        LogitechDeviceProviderOptions options = new();

        Assert.AreSame(LogitechDeviceDefinitions.Default, options.DeviceDefinitions);
        Assert.AreSame(LogitechDeviceDefinitions.Wireless, options.WirelessDeviceDefinitions);
        Assert.AreEqual<ImmutableArray<int>>(LogitechDeviceDefinitions.Receivers, options.ReceiverProductIds);
    }

    #endregion
}
