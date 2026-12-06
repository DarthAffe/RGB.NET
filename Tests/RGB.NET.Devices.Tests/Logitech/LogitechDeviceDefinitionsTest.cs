using System;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.Logitech;
using RGB.NET.HID;

namespace RGB.NET.Devices.Tests.Logitech;

[TestClass]
public class LogitechDeviceDefinitionsTest
{
    #region Constants

    private const string DEVICE = """ "productId": 1, "type": "Mouse", "model": "Test", """;

    #endregion

    #region Helper

    private static HidDeviceDefinitions<LogitechDeviceData> Load(string json) => LogitechDeviceDefinitions.Load(new MemoryStream(Encoding.UTF8.GetBytes(json)), "test.json");

    #endregion

    #region Tests

    [TestMethod]
    public void ContainsAllKnownDevices()
    {
        Assert.HasCount(60, LogitechDeviceDefinitions.Default);
        Assert.HasCount(12, LogitechDeviceDefinitions.Wireless);
        Assert.HasCount(6, LogitechDeviceDefinitions.Receivers);
    }

    [TestMethod]
    public void AdditionalDefinitionsAreLoaded()
    {
        HidDeviceDefinitions<LogitechDeviceData> definitions = Load("""
                                                                   {
                                                                     "vendorId": "0x046D",
                                                                     "devices": [
                                                                       { "productId": "0xFFF0", "type": "Keyboard", "model": "New Keyboard", "kind": "PerKey" },
                                                                       { "productId": "0xFFF1", "type": "Mouse", "model": "New Mouse", "kind": "Zones", "zoneType": "Mouse", "zones": 2, "zoneOffset": 1 },
                                                                       { "productId": "0xFFF2", "type": "Headset", "model": "New Headset", "kind": "PerDevice" }
                                                                     ]
                                                                   }
                                                                   """);

        Assert.HasCount(3, definitions);
        Assert.IsTrue(definitions.TryGet(LogitechDeviceDefinitions.VENDOR_ID, 0xFFF0, out HidDeviceDefinition<LogitechDeviceData> keyboard));
        Assert.AreEqual(new LogitechPerKeyData(LedMappings.PerKey), keyboard.ProviderData);
        Assert.IsTrue(definitions.TryGet(LogitechDeviceDefinitions.VENDOR_ID, 0xFFF1, out HidDeviceDefinition<LogitechDeviceData> mouse));
        Assert.AreEqual(new LogitechZoneData(LedMappings.ZoneMouse, LogitechDeviceType.Mouse, 2, 1), mouse.ProviderData);
        Assert.IsTrue(definitions.TryGet(LogitechDeviceDefinitions.VENDOR_ID, 0xFFF2, out HidDeviceDefinition<LogitechDeviceData> headset));
        Assert.AreEqual(new LogitechPerDeviceData(LedMappings.Device), headset.ProviderData);
    }

    [TestMethod]
    public void PerKeyDevicesCanHaveAMappingOfTheirOwn()
    {
        HidDeviceDefinitions<LogitechDeviceData> definitions = Load("""{ "vendorId": 1, "devices": [ { "productId": 1, "type": "Keypad", "model": "Test", "kind": "PerKey", "ledMapping": { "Keypad1": "G_1", "KEYPAD2": "G_2" } } ] }""");

        LogitechPerKeyData data = Assert.IsInstanceOfType<LogitechPerKeyData>(definitions.Single().ProviderData);
        CollectionAssert.AreEqual(new[] { (LedId.Keypad1, LogitechLedId.G_1), (LedId.Keypad2, LogitechLedId.G_2) }, data.LedMapping.ToArray());
    }

    [TestMethod]
    public void PerKeyDevicesCanNameTheirMapping()
    {
        HidDeviceDefinitions<LogitechDeviceData> definitions = Load("""{ "vendorId": 1, "devices": [ { "productId": 1, "type": "Keyboard", "model": "Test", "kind": "PerKey", "ledMapping": "PerKey" } ] }""");

        Assert.AreSame(LedMappings.PerKey, Assert.IsInstanceOfType<LogitechPerKeyData>(definitions.Single().ProviderData).LedMapping);
    }

    [TestMethod]
    [DataRow("""{ "vendorId": 1, "devices": [ {""" + DEVICE + """ "kind": "PerKey", "ledMapping": { "Mouse1": "g_1" } } ] }""", "\"g_1\"", "'g_1' is not a valid key for 'Mouse1'.")]
    [DataRow("""{ "vendorId": 1, "devices": [ {""" + DEVICE + """ "kind": "PerDevice", "ledMapping": { "Mouse1": "G_1" } } ] }""", "\"ledMapping\"", "Unknown property 'ledMapping'.")]
    [DataRow("""{ "vendorId": 1, "devices": [ {""" + DEVICE + """ "kind": "Zone" } ] }""", "\"Zone\"", "'Zone' is not a valid value of 'kind'. Valid values are: PerKey, Zones, PerDevice.")]
    [DataRow("""{ "vendorId": 1, "devices": [ {""" + DEVICE + """ "kind": "PerKey", "zones": 2 } ] }""", "\"zones\"", "Unknown property 'zones'.")]
    [DataRow("""{ "vendorId": 1, "devices": [ {""" + DEVICE + """ "kind": "Zones", "zones": 2 } ] }""", "{ \"productId\"", "The device has no 'zoneType'.")]
    [DataRow("""{ "vendorId": 1, "devices": [ {""" + DEVICE + """ "kind": "Zones", "zoneType": "Mousepad", "zones": 2 } ] }""", "\"Mousepad\"", "'Mousepad' is not a valid value of 'zoneType'.")]
    [DataRow("""{ "vendorId": 1, "devices": [ {""" + DEVICE + """ "kind": "Zones", "zoneType": "Mouse", "zones": 0 } ] }""", "0 }", "A zone device needs at least one zone.")]
    [DataRow("""{ "vendorId": 1, "devices": [ {""" + DEVICE + """ "kind": "Zones", "zoneType": "Mouse", "zones": 1, "zoneOffset": -1 } ] }""", "-1", "The first zone cannot be negative.")]
    [DataRow("""{ "vendorId": 1, "devices": [ {""" + DEVICE + """ "kind": "Zones", "zoneType": "Mouse", "zones": 1000 } ] }""", "1000", "The device has zones without a led.")]
    public void InvalidDataIsAnError(string json, string marker, string message)
    {
        HidDefinitionError error = Assert.ThrowsExactly<HidDefinitionException>(() => Load(json)).Error;

        StringAssert.StartsWith(error.Message, message);
        Assert.AreEqual((1, json.IndexOf(marker, StringComparison.Ordinal) + 1), (error.Line, error.Position));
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
