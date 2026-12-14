using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.Razer;
using RGB.NET.Devices.Razer.Native;
using RGB.NET.HID;

namespace RGB.NET.Devices.Tests.Razer;

[TestClass]
public class RazerDeviceDefinitionsTest
{
    #region Helper

    private static HidDeviceDefinitions<RazerDeviceData> Load(string json) => RazerDeviceDefinitions.Load(new MemoryStream(Encoding.UTF8.GetBytes(json)), "test.json");

    #endregion

    #region Tests

    [TestMethod]
    public void ContainsAllKnownDevices() => Assert.HasCount(237, RazerDeviceDefinitions.Default);

    [TestMethod]
    public void AdditionalDefinitionsAreLoaded()
    {
        HidDeviceDefinitions<RazerDeviceData> additional = Load("""
                                                               {
                                                                 "vendorId": "0x1532",
                                                                 "devices": [
                                                                   { "productId": "0xFFF0", "type": "Keyboard", "model": "New Blade", "ledMapping": "Blade", "endpoint": "LaptopKeyboard" }
                                                                 ]
                                                               }
                                                               """);

        HidDeviceDefinitions<RazerDeviceData> definitions = RazerDeviceDefinitions.Default.With(additional);

        Assert.HasCount(238, definitions);
        Assert.IsTrue(definitions.TryGet(RazerDeviceDefinitions.VENDOR_ID, 0xFFF0, out HidDeviceDefinition<RazerDeviceData> blade));
        Assert.AreEqual("New Blade", blade.Model);
        Assert.AreSame(LedMappings.Blade, blade.ProviderData.LedMapping);
        Assert.AreEqual(RazerEndpointType.LaptopKeyboard, blade.ProviderData.Endpoint);
    }

    [TestMethod]
    public void EveryMappingCanBeReferenced()
    {
        foreach (PropertyInfo property in typeof(LedMappings).GetProperties())
        {
            HidDeviceDefinitions<RazerDeviceData> definitions = Load($$"""{ "vendorId": 1, "devices": [ { "productId": 1, "type": "Mouse", "model": "Test", "ledMapping": "{{property.Name}}", "endpoint": "Mouse" } ] }""");

            Assert.AreSame(property.GetValue(null), definitions.Single().ProviderData.LedMapping, property.Name);
        }
    }

    [TestMethod]
    public void AMappingCanBeInline()
    {
        HidDeviceDefinitions<RazerDeviceData> definitions = Load("""{ "vendorId": 1, "devices": [ { "productId": 1, "type": "Mouse", "model": "Test", "ledMapping": { "Mouse1": 0, "mouse2": "0x07" }, "endpoint": "Mouse" } ] }""");

        LedMapping<int> mapping = definitions.Single().ProviderData.LedMapping;
        CollectionAssert.AreEqual(new[] { (LedId.Mouse1, 0), (LedId.Mouse2, 7) }, mapping.ToArray());
    }

    [TestMethod]
    [DataRow("-1")]
    [DataRow("\"Left\"")]
    public void InlineKeysAreIndices(string key)
    {
        string json = $$"""{ "vendorId": 1, "devices": [ { "productId": 1, "type": "Mouse", "model": "Test", "ledMapping": { "Mouse1": {{key}} }, "endpoint": "Mouse" } ] }""";

        HidDefinitionError error = Assert.ThrowsExactly<HidDefinitionException>(() => Load(json)).Error;

        Assert.AreEqual($"'{key.Trim('"')}' is not a valid key for 'Mouse1'.", error.Message);
        Assert.AreEqual((1, json.IndexOf(key, StringComparison.Ordinal) + 1), (error.Line, error.Position));
    }

    [TestMethod]
    [DataRow("None")]
    [DataRow("All")]
    public void TheEndpointHasToBeASingleOne(string endpoint)
    {
        string json = $$"""{ "vendorId": 1, "devices": [ { "productId": 1, "type": "Mouse", "model": "Test", "ledMapping": "Mouse", "endpoint": "{{endpoint}}" } ] }""";

        HidDefinitionError error = Assert.ThrowsExactly<HidDefinitionException>(() => Load(json)).Error;

        Assert.AreEqual($"A device needs exactly one endpoint, '{endpoint}' is not one.", error.Message);
        Assert.AreEqual((1, json.IndexOf($"\"{endpoint}\"", StringComparison.Ordinal) + 1), (error.Line, error.Position));
    }

    [TestMethod]
    public void AnUnknownMappingListsTheKnownOnes()
    {
        HidDefinitionError error = Assert.ThrowsExactly<HidDefinitionException>(() => Load("""{ "vendorId": 1, "devices": [ { "productId": 1, "type": "Mouse", "model": "Test", "ledMapping": "Mice", "endpoint": "Mouse" } ] }""")).Error;

        Assert.AreEqual("'Mice' is not a known value of 'ledMapping'. Known values are: BlackWidowV4LowProfileHyperSpeed, Blade, ChromaLink, Headset, Keyboard, Keypad, Mouse, Mousepad.", error.Message);
    }

    [TestMethod]
    public void AllDevicesUseTheRazerVendorId()
        => Assert.IsTrue(RazerDeviceDefinitions.Default.All(x => x.VendorId == RazerDeviceDefinitions.VENDOR_ID));

    [TestMethod]
    public void AllDevicesUseExactlyOneEndpoint()
    {
        foreach (HidDeviceDefinition<RazerDeviceData> definition in RazerDeviceDefinitions.Default)
            Assert.IsTrue(RazerDeviceProviderOptions.IsSingleEndpoint(definition.ProviderData.Endpoint), $"{definition.Model} uses '{definition.ProviderData.Endpoint}'.");
    }

    [TestMethod]
    public void KeyboardsAndMiceHaveAMapping()
    {
        foreach (HidDeviceDefinition<RazerDeviceData> definition in RazerDeviceDefinitions.Default)
            if (definition.ProviderData.Endpoint is RazerEndpointType.Keyboard or RazerEndpointType.LaptopKeyboard or RazerEndpointType.Mouse)
                Assert.IsNotEmpty(definition.ProviderData.LedMapping, $"{definition.Model} has no mapping.");
    }

    [TestMethod]
    public void BladesUseTheBladeMapping()
    {
        Assert.IsTrue(RazerDeviceDefinitions.Default.TryGet(RazerDeviceDefinitions.VENDOR_ID, 0x029F, out HidDeviceDefinition<RazerDeviceData> blade));
        Assert.AreSame(LedMappings.Blade, blade.ProviderData.LedMapping);
    }

    [TestMethod]
    public void MappingsAreFrozen()
    {
        Assert.IsTrue(LedMappings.Keyboard.IsFrozen);
        Assert.IsTrue(LedMappings.Blade.IsFrozen);
        Assert.IsTrue(LedMappings.Mouse.IsFrozen);
        Assert.IsTrue(LedMappings.Mousepad.IsFrozen);
        Assert.IsTrue(LedMappings.Headset.IsFrozen);
        Assert.IsTrue(LedMappings.Keypad.IsFrozen);
        Assert.IsTrue(LedMappings.ChromaLink.IsFrozen);
    }

    [TestMethod]
    [DataRow(nameof(LedMappings.Keyboard), _Defines.KEYBOARD_MAX_LEDS)]
    [DataRow(nameof(LedMappings.Blade), _Defines.KEYBOARD_MAX_LEDS)]
    [DataRow(nameof(LedMappings.Mouse), _Defines.MOUSE_MAX_LEDS)]
    public void MappingsStayInsideTheMatrix(string name, int ledCount)
    {
        LedMapping<int> mapping = name switch
        {
            nameof(LedMappings.Keyboard) => LedMappings.Keyboard,
            nameof(LedMappings.Blade) => LedMappings.Blade,
            _ => LedMappings.Mouse
        };

        Assert.IsNotEmpty(mapping);
        foreach ((LedId ledId, int index) in mapping)
            Assert.IsTrue((index >= 0) && (index < ledCount), $"{ledId} is mapped to {index}.");
    }

    #endregion
}
