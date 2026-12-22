using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.SteelSeries;
using RGB.NET.HID;

namespace RGB.NET.Devices.Tests.SteelSeries;

[TestClass]
public class SteelSeriesDeviceDefinitionsTest
{
    #region Helper

    private static HidDeviceDefinitions<SteelSeriesDeviceData> Load(string json) => SteelSeriesDeviceDefinitions.Load(new MemoryStream(Encoding.UTF8.GetBytes(json)), "test.json");

    #endregion

    #region Tests

    [TestMethod]
    public void ContainsAllKnownDevices() => Assert.HasCount(73, SteelSeriesDeviceDefinitions.Default);

    [TestMethod]
    public void AdditionalDefinitionsAreLoaded()
    {
        HidDeviceDefinitions<SteelSeriesDeviceData> additional = Load("""
                                                                     {
                                                                       "vendorId": "0x1038",
                                                                       "devices": [
                                                                         { "productId": "0xFFF0", "type": "Mousepad", "model": "New Mousepad", "ledMapping": "MousepadTwelveZone", "deviceType": "TwelveZone" }
                                                                       ]
                                                                     }
                                                                     """);

        HidDeviceDefinitions<SteelSeriesDeviceData> definitions = SteelSeriesDeviceDefinitions.Default.With(additional);

        Assert.HasCount(74, definitions);
        Assert.IsTrue(definitions.TryGet(SteelSeriesDeviceDefinitions.VENDOR_ID, 0xFFF0, out HidDeviceDefinition<SteelSeriesDeviceData> mousepad));
        Assert.AreEqual(new HidDeviceDefinition<SteelSeriesDeviceData>(SteelSeriesDeviceDefinitions.VENDOR_ID, 0xFFF0, RGBDeviceType.Mousepad, "New Mousepad",
                                                                       new SteelSeriesDeviceData(LedMappings.MousepadTwelveZone, SteelSeriesDeviceType.TwelveZone)), mousepad);
    }

    [TestMethod]
    public void EveryMappingCanBeReferenced()
    {
        foreach (PropertyInfo property in typeof(LedMappings).GetProperties())
        {
            HidDeviceDefinitions<SteelSeriesDeviceData> definitions = Load($$"""{ "vendorId": 1, "devices": [ { "productId": 1, "type": "Mouse", "model": "Test", "ledMapping": "{{property.Name}}", "deviceType": "OneZone" } ] }""");

            Assert.AreSame(property.GetValue(null), definitions.Single().ProviderData.LedMapping, property.Name);
        }
    }

    [TestMethod]
    public void AMappingCanBeInline()
    {
        HidDeviceDefinitions<SteelSeriesDeviceData> definitions = Load("""{ "vendorId": 1, "devices": [ { "productId": 1, "type": "Mouse", "model": "Test", "ledMapping": { "Mouse1": "ZoneOne", "Mouse2": "Logo" }, "deviceType": "TwoZone" } ] }""");

        LedMapping<SteelSeriesLedId> mapping = definitions.Single().ProviderData.LedMapping;
        CollectionAssert.AreEqual(new[] { (LedId.Mouse1, SteelSeriesLedId.ZoneOne), (LedId.Mouse2, SteelSeriesLedId.Logo) }, mapping.ToArray());
    }

    [TestMethod]
    [DataRow("\"zoneOne\"")]
    [DataRow("0")]
    public void InlineKeysAreTheNamesOfTheZones(string key)
    {
        string json = $$"""{ "vendorId": 1, "devices": [ { "productId": 1, "type": "Mouse", "model": "Test", "ledMapping": { "Mouse1": {{key}} }, "deviceType": "OneZone" } ] }""";

        HidDefinitionError error = Assert.ThrowsExactly<HidDefinitionException>(() => Load(json)).Error;

        Assert.AreEqual($"'{key.Trim('"')}' is not a valid key for 'Mouse1'.", error.Message);
        Assert.AreEqual((1, json.IndexOf(key, StringComparison.Ordinal) + 1), (error.Line, error.Position));
    }

    [TestMethod]
    public void AnUnknownDeviceTypeIsAnError()
    {
        const string JSON = """{ "vendorId": 1, "devices": [ { "productId": 1, "type": "Mouse", "model": "Test", "ledMapping": "MouseOneZone", "deviceType": "rgb-1-zone" } ] }""";

        HidDefinitionError error = Assert.ThrowsExactly<HidDefinitionException>(() => Load(JSON)).Error;

        StringAssert.StartsWith(error.Message, "'rgb-1-zone' is not a valid value of 'deviceType'. Valid values are: PerKey, OneZone,");
        Assert.AreEqual((1, JSON.IndexOf("\"rgb-1-zone\"", StringComparison.Ordinal) + 1), (error.Line, error.Position));
    }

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
    [DataRow(nameof(LedMappings.KeyboardMappingUk))]
    [DataRow(nameof(LedMappings.KeyboardTklMappingUk))]
    [DataRow(nameof(LedMappings.KeyboardNotebookMappingUk))]
    public void UkKeyboardsHaveTheISOKeys(string name)
    {
        LedMapping<SteelSeriesLedId> mapping = (LedMapping<SteelSeriesLedId>)typeof(LedMappings).GetProperty(name)!.GetValue(null)!;

        Assert.AreEqual(SteelSeriesLedId.Return, mapping[LedId.Keyboard_Enter]);
        Assert.AreEqual(SteelSeriesLedId.Pound, mapping[LedId.Keyboard_NonUsTilde]);
        Assert.AreEqual(SteelSeriesLedId.NonUsBackslash, mapping[LedId.Keyboard_NonUsBackslash]);
        Assert.AreEqual("backquote", mapping[LedId.Keyboard_GraveAccentAndTilde].GetAPIName());
    }

    [TestMethod]
    public void EveryZoneAndDeviceTypeHasAnApiName()
    {
        // The names are looked up by value, a missing one throws when the provider is loaded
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
