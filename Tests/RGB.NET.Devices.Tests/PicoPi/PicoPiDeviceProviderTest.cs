using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.PicoPi;
using RGB.NET.HID;

namespace RGB.NET.Devices.Tests.PicoPi;

[TestClass]
public class PicoPiDeviceProviderTest
{
    #region Helper

    private static HidDeviceDefinition<PicoPiDeviceData> Definition
    {
        get
        {
            Assert.IsTrue(PicoPiDeviceDefinitions.Default.TryGet(PicoPiDeviceDefinitions.VENDOR_ID, PicoPiDeviceDefinitions.HID_BULK_CONTROLLER_PID, out HidDeviceDefinition<PicoPiDeviceData> definition));
            return definition;
        }
    }

    private static PicoPiConnection Connection(string id, UpdateMode updateMode = UpdateMode.Auto, params (int channel, int ledCount, int pin)[] channels)
        => new(new TestHidDevice(PicoPiDeviceDefinitions.VENDOR_ID, PicoPiDeviceDefinitions.HID_BULK_CONTROLLER_PID), new PicoPiFirmwareInfo(id, 3, channels), new PicoPiBoard(1), updateMode);

    private static PicoPiDeviceDescriptor Descriptor(string id, int channel, int ledCount, int pin = 2)
        => new("PicoPi", Definition, Connection(id, channels: (channel, ledCount, pin)), channel, ledCount, pin);

    private static PicoPiDeviceProviderOptions WithDevice(PicoPiDeviceData data)
        => new() { DeviceDefinitions = PicoPiDeviceDefinitions.Default.With([new(0x1234, 0x5678, RGBDeviceType.LedStripe, "Broken", data)]) };

    #endregion

    #region Tests

    [TestMethod]
    public void EveryChannelHasItsOwnId()
    {
        Assert.AreEqual(new DeviceId("PicoPi", "E6605838833A2B2F:1"), Descriptor("E6605838833A2B2F", 1, 50).Id);
        Assert.AreEqual(Descriptor("A", 1, 50).Id, Descriptor("A", 1, 20).Id);

        Assert.AreNotEqual(Descriptor("A", 1, 50).Id, Descriptor("A", 2, 50).Id);
        Assert.AreNotEqual(Descriptor("A", 1, 50).Id, Descriptor("B", 1, 50).Id);
    }

    [TestMethod]
    public void AnotherLedCountHasAnotherSignature()
    {
        Assert.AreEqual(Descriptor("A", 1, 50).LedSignature, Descriptor("B", 2, 50).LedSignature);
        Assert.AreNotEqual(Descriptor("A", 1, 50).LedSignature, Descriptor("A", 1, 20).LedSignature);
    }

    [TestMethod]
    public void TheDeviceInfoTellsTheChannel()
    {
        PicoPiRGBDeviceInfo info = new(Descriptor("E6605838833A2B2F", 2, 30, 7), "RGB.NET WS2812B-Controller");

        Assert.AreEqual(RGBDeviceType.LedStripe, info.DeviceType);
        Assert.AreEqual("RGB.NET", info.Manufacturer);
        Assert.AreEqual("WS2812B-Controller", info.Model);
        Assert.AreEqual("RGB.NET WS2812B-Controller", info.DeviceName);
        Assert.AreEqual("E6605838833A2B2F", info.Id);
        Assert.AreEqual((3, 2, 30, 7), (info.Version, info.Channel, info.LedCount, info.Pin));
    }

    [TestMethod]
    public void TheStripeMappingCoversTheLongestChannel()
    {
        Assert.IsTrue(LedMappings.StripeMapping.IsFrozen);
        Assert.AreEqual(LedMappings.MAX_LEDS_PER_CHANNEL, LedMappings.StripeMapping.Count);

        CollectionAssert.AreEqual(Enumerable.Range(0, 3).Select(x => LedId.LedStripe1 + x).ToArray(),
                                  PicoPiDeviceDescriptor.GetLedIds(LedMappings.StripeMapping, 3).ToArray());
        Assert.AreEqual(LedId.LedStripe1 + (LedMappings.MAX_LEDS_PER_CHANNEL - 1), PicoPiDeviceDescriptor.GetLedIds(LedMappings.StripeMapping, LedMappings.MAX_LEDS_PER_CHANNEL).Last());
    }

    [TestMethod]
    public void LedsWithoutAMappingArentPartOfTheChannel()
    {
        LedMapping<int> mapping = new LedMapping<int> { { LedId.Custom1, 0 }, { LedId.Custom2, 2 } }.Freeze();

        CollectionAssert.AreEqual(new[] { LedId.Custom1, LedId.Custom2 }, PicoPiDeviceDescriptor.GetLedIds(mapping, 5).ToArray());
    }

    [TestMethod]
    [DataRow(UpdateMode.HID, 300, false)]
    [DataRow(UpdateMode.BULK, 1, true)]
    [DataRow(UpdateMode.Auto, 40, false)]
    [DataRow(UpdateMode.Auto, 41, true)]
    public void BulkIsUsedForMoreThanTwoHidReports(UpdateMode updateMode, int ledCount, bool usesBulk)
        => Assert.AreEqual(usesBulk, PicoPiConnection.WantsBulk(updateMode, [(1, ledCount, 0)]));

    [TestMethod]
    public void TheHidReportsOfAllChannelsCount()
    {
        Assert.IsFalse(PicoPiConnection.WantsBulk(UpdateMode.Auto, [(1, 20, 0), (2, 20, 0), (3, 0, 0)]));
        // three leds, but every channel needs its own report
        Assert.IsTrue(PicoPiConnection.WantsBulk(UpdateMode.Auto, [(1, 1, 0), (2, 1, 0), (3, 1, 0)]));
    }

    [TestMethod]
    public void OnlyTheLastConnectionTurnsTheLedsOff()
    {
        PicoPiBoard board = new(1);
        PicoPiConnection first = Connection("A");
        PicoPiConnection second = Connection("A");

        board.OnOpened(first);
        board.OnOpened(second);

        Assert.IsFalse(board.OnClosed(first));
        Assert.IsTrue(board.OnClosed(second));
    }

    [TestMethod]
    public void TheOptionsAreValid()
    {
        using PicoPiDeviceProvider provider = new();

        Assert.AreEqual("PicoPi", provider.Name);
        Assert.AreEqual(ProviderState.Stopped, provider.State);
    }

    [TestMethod]
    public void TheDefaultsAreTheKnownDevices()
    {
        PicoPiDeviceProviderOptions options = new();

        Assert.AreSame(PicoPiDeviceDefinitions.Default, options.DeviceDefinitions);
        Assert.AreEqual(UpdateMode.Auto, options.UpdateMode);
    }

    [TestMethod]
    public void DefinitionsAreRequired()
        => Assert.ThrowsExactly<ArgumentException>(() => new PicoPiDeviceProvider(new PicoPiDeviceProviderOptions { DeviceDefinitions = null! }));

    [TestMethod]
    public void MappingsAreRequired()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new PicoPiDeviceProvider(WithDevice(new PicoPiDeviceData(null!))));
        Assert.ThrowsExactly<ArgumentException>(() => new PicoPiDeviceProvider(WithDevice(null!)));
    }

    [TestMethod]
    public void TheUpdateModeHasToBeKnown()
        => Assert.ThrowsExactly<ArgumentException>(() => new PicoPiDeviceProvider(new PicoPiDeviceProviderOptions { UpdateMode = (UpdateMode)42 }));

    #endregion
}
