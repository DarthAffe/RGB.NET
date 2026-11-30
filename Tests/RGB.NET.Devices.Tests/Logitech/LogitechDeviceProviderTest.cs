using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.Logitech;
using RGB.NET.Devices.Logitech.Native;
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

    private static LogitechDeviceDescriptor Descriptor(LogitechDeviceData data, string model = "Test")
        => new("Logitech", new HidDeviceDefinition<LogitechDeviceData>(LogitechDeviceDefinitions.VENDOR_ID, 0xFFFF, RGBDeviceType.Unknown, model, data));

    private static LogitechDeviceProviderOptions WithDevice(LogitechDeviceData data)
        => new() { DeviceDefinitions = LogitechDeviceDefinitions.Default.With([new(LogitechDeviceDefinitions.VENDOR_ID, 0xFFFF, RGBDeviceType.Unknown, "Broken", data)]) };

    // the watcher waits until the device list is quiet, so the fake time is moved on while waiting
    private static async Task<string[]> NextSnapshotAsync(IAsyncEnumerator<DeviceEvent<LogitechDeviceDescriptor>> watch, FakeTimeProvider time)
    {
        Task<bool> next = watch.MoveNextAsync().AsTask();
        DateTime end = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (!next.IsCompleted)
        {
            if (DateTime.UtcNow > end) throw new AssertFailedException("The watcher didn't report a snapshot in time.");

            time.Advance(TimeSpan.FromMilliseconds(500));
            await Task.Delay(10);
        }

        Assert.IsTrue(await next);
        return [.. Assert.IsInstanceOfType<DeviceEvent<LogitechDeviceDescriptor>.Snapshot>(watch.Current).Present.Select(x => x.Model).Order()];
    }

    #endregion

    #region Tests

    [TestMethod]
    public async Task TheWirelessDevicesOfAReceiverAreReported()
    {
        TestHidDeviceList devices = new();
        devices.Add(new TestHidDevice(LogitechDeviceDefinitions.VENDOR_ID, 0xC336));
        devices.Add(new TestLightspeedReceiver(0xC539, 0x4079));
        FakeTimeProvider time = new();
        using LogitechDeviceProvider provider = new(new LogitechDeviceProviderOptions { TimeProvider = time }, null, devices);

        await using HidDeviceWatcher<LogitechDeviceDescriptor, LogitechDeviceData> watcher = provider.CreateHidWatcher();
        await using IAsyncEnumerator<DeviceEvent<LogitechDeviceDescriptor>> watch = watcher.WatchAsync(CancellationToken.None).GetAsyncEnumerator();

        CollectionAssert.AreEqual(new[] { "G Pro Wireless", "G213" }, await NextSnapshotAsync(watch, time));
    }

    [TestMethod]
    public async Task TheReceiverIsOnlyAskedAgainAfterItWasPluggedIn()
    {
        TestHidDeviceList devices = new();
        TestLightspeedReceiver receiver = new(0xC539, 0x4079);
        devices.Add(receiver);
        FakeTimeProvider time = new();
        using LogitechDeviceProvider provider = new(new LogitechDeviceProviderOptions { TimeProvider = time }, null, devices);

        await using HidDeviceWatcher<LogitechDeviceDescriptor, LogitechDeviceData> watcher = provider.CreateHidWatcher();
        await using IAsyncEnumerator<DeviceEvent<LogitechDeviceDescriptor>> watch = watcher.WatchAsync(CancellationToken.None).GetAsyncEnumerator();
        CollectionAssert.AreEqual(new[] { "G Pro Wireless" }, await NextSnapshotAsync(watch, time));

        // another device was plugged in, the receiver isn't bothered
        Task<string[]> next = NextSnapshotAsync(watch, time);
        devices.RaiseChanged();
        CollectionAssert.AreEqual(new[] { "G Pro Wireless" }, await next);
        Assert.AreEqual(1, receiver.OpenCount);

        next = NextSnapshotAsync(watch, time);
        devices.Remove(receiver);
        Assert.IsEmpty(await next);

        // a device switched on while the receiver was unplugged is found once it's back
        receiver.WirelessProductIds = [0x4079, 0x405F];
        next = NextSnapshotAsync(watch, time);
        devices.Add(receiver);
        CollectionAssert.AreEqual(new[] { "G Pro Wireless", "POWERPLAY" }, await next);
        Assert.AreEqual(2, receiver.OpenCount);
        Assert.AreEqual(0, receiver.OpenStreams);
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
        // one zone as well, but the second one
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

        // the queue rounds to percentages, so every step it hands over comes back exactly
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
