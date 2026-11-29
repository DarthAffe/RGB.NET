using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Devices.Logitech;
using RGB.NET.HID;

namespace RGB.NET.Devices.Tests.Logitech;

[TestClass]
public class LogitechDeviceDefinitionsTest
{
    #region Tests

    [TestMethod]
    public void ContainsAllKnownDevices()
    {
        Assert.HasCount(60, LogitechDeviceDefinitions.Default);
        Assert.HasCount(12, LogitechDeviceDefinitions.Wireless);
        Assert.HasCount(6, LogitechDeviceDefinitions.Receivers);
    }

    [TestMethod]
    public void AllDevicesUseTheLogitechVendorId()
    {
        Assert.IsTrue(LogitechDeviceDefinitions.Default.All(x => x.VendorId == LogitechDeviceDefinitions.VENDOR_ID));
        Assert.IsTrue(LogitechDeviceDefinitions.Wireless.All(x => x.VendorId == LogitechDeviceDefinitions.VENDOR_ID));
    }

    [TestMethod]
    public void AllDefinitionsAreValid()
    {
        foreach (HidDeviceDefinition<LogitechDeviceData> definition in LogitechDeviceDefinitions.Default.Concat(LogitechDeviceDefinitions.Wireless))
            Assert.IsNull(LogitechDeviceProviderOptions.GetError(definition.ProviderData), $"{definition.Model} is invalid.");
    }

    [TestMethod]
    public void ZoneDevicesUseTheMappingOfTheirType()
    {
        foreach (HidDeviceDefinition<LogitechDeviceData> definition in LogitechDeviceDefinitions.Default.Concat(LogitechDeviceDefinitions.Wireless))
            if (definition.ProviderData is LogitechZoneData zone)
                Assert.AreSame(zone.ZoneType switch
                               {
                                   LogitechDeviceType.Keyboard => LedMappings.ZoneKeyboard,
                                   LogitechDeviceType.Mouse => LedMappings.ZoneMouse,
                                   LogitechDeviceType.Headset => LedMappings.ZoneHeadset,
                                   LogitechDeviceType.Mousemat => LedMappings.ZoneMousepad,
                                   _ => LedMappings.ZoneSpeaker
                               }, zone.LedMapping, $"{definition.Model} uses the wrong mapping.");
    }

    [TestMethod]
    public void TheG600IsASingleColorDevice()
    {
        Assert.IsTrue(LogitechDeviceDefinitions.Default.TryGet(LogitechDeviceDefinitions.VENDOR_ID, 0xC24A, out HidDeviceDefinition<LogitechDeviceData> g600));
        Assert.IsInstanceOfType<LogitechPerDeviceData>(g600.ProviderData);
    }

    [TestMethod]
    public void SomeReceiversAreDefinedAsTheDeviceTheyComeWith()
    {
        int[] defined = [.. LogitechDeviceDefinitions.Receivers.Where(x => LogitechDeviceDefinitions.Default.TryGet(LogitechDeviceDefinitions.VENDOR_ID, x, out _))];

        CollectionAssert.AreEquivalent(new[] { 0xC53A, 0xC541, 0xC547 }, defined);
    }

    [TestMethod]
    public void MappingsAreFrozen()
    {
        Assert.IsTrue(LedMappings.PerKey.IsFrozen);
        Assert.IsTrue(LedMappings.Device.IsFrozen);
        Assert.IsTrue(LedMappings.ZoneKeyboard.IsFrozen);
        Assert.IsTrue(LedMappings.ZoneMouse.IsFrozen);
        Assert.IsTrue(LedMappings.ZoneHeadset.IsFrozen);
        Assert.IsTrue(LedMappings.ZoneMousepad.IsFrozen);
        Assert.IsTrue(LedMappings.ZoneSpeaker.IsFrozen);
    }

    #endregion
}
