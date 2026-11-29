using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.SteelSeries;
using RGB.NET.HID;

namespace RGB.NET.Devices.Tests.SteelSeries;

[TestClass]
public class SteelSeriesDeviceDefinitionsTest
{
    #region Tests

    [TestMethod]
    public void ContainsAllKnownDevices() => Assert.HasCount(73, SteelSeriesDeviceDefinitions.Default);

    [TestMethod]
    public void AllDevicesUseTheSteelSeriesVendorId() => Assert.IsTrue(SteelSeriesDeviceDefinitions.Default.All(x => x.VendorId == SteelSeriesDeviceDefinitions.VENDOR_ID));

    [TestMethod]
    public void AllDefinitionsAreValid()
    {
        foreach (HidDeviceDefinition<SteelSeriesDeviceData> definition in SteelSeriesDeviceDefinitions.Default)
            Assert.IsNull(SteelSeriesDeviceProviderOptions.GetError(definition.ProviderData), $"{definition.Model} is invalid.");
    }

    [TestMethod]
    public void ZoneDevicesHaveOneLedPerZone()
    {
        foreach (HidDeviceDefinition<SteelSeriesDeviceData> definition in SteelSeriesDeviceDefinitions.Default)
        {
            int? zones = definition.ProviderData.DeviceType switch
            {
                SteelSeriesDeviceType.PerKey => null,
                SteelSeriesDeviceType.OneZone => 1,
                SteelSeriesDeviceType.TwoZone => 2,
                SteelSeriesDeviceType.ThreeZone => 3,
                SteelSeriesDeviceType.FourZone => 4,
                SteelSeriesDeviceType.EightZone => 8,
                SteelSeriesDeviceType.TenZone => 10,
                SteelSeriesDeviceType.TwelveZone => 12,
                SteelSeriesDeviceType.OneHundredAndThreeZone => 103,
                _ => throw new AssertFailedException($"{definition.Model} uses the untested device type {definition.ProviderData.DeviceType}.")
            };

            if (zones != null)
                Assert.AreEqual(zones, definition.ProviderData.LedMapping.Count, $"{definition.Model} has the wrong number of zones.");
        }
    }

    [TestMethod]
    public void EveryZoneAndDeviceTypeHasAnApiName()
    {
        // the names are looked up by value, a missing one throws when the provider is loaded
        Assert.HasCount(Enum.GetValues<SteelSeriesLedId>().Length, Enum.GetValues<SteelSeriesLedId>().Select(x => x.GetAPIName()).Distinct());
        Assert.HasCount(Enum.GetValues<SteelSeriesDeviceType>().Length, Enum.GetValues<SteelSeriesDeviceType>().Select(x => x.GetAPIName()).Distinct());

        Assert.AreEqual("rgb-per-key-zones", SteelSeriesDeviceType.PerKey.GetAPIName());
        Assert.AreEqual("rgb-103-zone", SteelSeriesDeviceType.OneHundredAndThreeZone.GetAPIName());
        Assert.AreEqual("one", SteelSeriesLedId.ZoneOne.GetAPIName());
        Assert.AreEqual("logo", SteelSeriesLedId.Logo.GetAPIName());
    }

    [TestMethod]
    public void MappingsAreFrozen()
    {
        LedMapping<SteelSeriesLedId>[] mappings = [.. typeof(LedMappings).GetProperties().Select(x => (LedMapping<SteelSeriesLedId>)x.GetValue(null)!)];

        Assert.HasCount(15, mappings);
        foreach (LedMapping<SteelSeriesLedId> mapping in mappings)
            Assert.IsTrue(mapping.IsFrozen);
    }

    #endregion
}
