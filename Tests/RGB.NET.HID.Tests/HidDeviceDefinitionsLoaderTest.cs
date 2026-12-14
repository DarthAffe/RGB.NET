using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;

namespace RGB.NET.HID.Tests;

[TestClass]
public class HidDeviceDefinitionsLoaderTest
{
    #region Constants

    private const string DEVICE = """ "type": "Keyboard", "model": "Test", "mapping": "Keyboard", "endpoint": "Wired" """;

    private static readonly Dictionary<string, int> MAPPINGS = new() { ["Mouse"] = 2, ["Keyboard"] = 1 };

    #endregion

    #region Helper

    private enum TestEndpoint
    {
        Wired,
        Dongle
    }

    private sealed record TestData(int Mapping, TestEndpoint Endpoint, int Zones);

    private static TestData ReadData(HidDefinitionProperties properties)
    {
        int zones = properties.GetInt32("zones", 1);
        if (zones < 1) throw properties.CreateError("zones", "A device has at least one zone.");

        return new TestData(properties.GetValue("mapping", MAPPINGS), properties.GetEnum<TestEndpoint>("endpoint"), zones);
    }

    private static HidDeviceDefinitions<TestData> Load(string json) => Load(Encoding.UTF8.GetBytes(json));

    private static HidDeviceDefinitions<TestData> Load(byte[] json) => HidDeviceDefinitionsLoader.Load(new MemoryStream(json), ReadData, "test.json");

    private static HidDefinitionError LoadError(string json) => Assert.ThrowsExactly<HidDefinitionException>(() => Load(json)).Error;

    #endregion

    #region Tests

    [TestMethod]
    public void TheDevicesAreRead()
    {
        HidDeviceDefinitions<TestData> definitions = Load("""
                                                          // The devices of the vendor
                                                          {
                                                            "vendorId": "0x1234",
                                                            "devices": [
                                                              /* keyboards */
                                                              { "productId": "0x00ab", "type": "Keyboard", "model": "Test Keyboard", "mapping": "Keyboard", "endpoint": "Wired" },
                                                              { "vendorId": 22136, "productId": 2, "type": "Mouse", "model": "Test Mouse", "mapping": "Mouse", "endpoint": "Dongle", "zones": "0x10" },
                                                            ],
                                                          }
                                                          """);

        Assert.AreEqual(2, definitions.Count);
        Assert.IsTrue(definitions.TryGet(0x1234, 0x00AB, out HidDeviceDefinition<TestData> keyboard));
        Assert.AreEqual(new HidDeviceDefinition<TestData>(0x1234, 0x00AB, RGBDeviceType.Keyboard, "Test Keyboard", new TestData(1, TestEndpoint.Wired, 1)), keyboard);
        Assert.IsTrue(definitions.TryGet(0x5678, 0x0002, out HidDeviceDefinition<TestData> mouse));
        Assert.AreEqual(new HidDeviceDefinition<TestData>(0x5678, 0x0002, RGBDeviceType.Mouse, "Test Mouse", new TestData(2, TestEndpoint.Dongle, 16)), mouse);
    }

    [TestMethod]
    public void TheVendorIdOfTheFileCanFollowTheDevices()
    {
        HidDeviceDefinitions<TestData> definitions = Load($$"""{ "devices": [ { "productId": 1, {{DEVICE}} } ], "vendorId": 4660 }""");

        Assert.IsTrue(definitions.TryGet(0x1234, 0x0001, out _));
    }

    [TestMethod]
    public void TheSchemaAndTheFormatAreAllowed()
        => Assert.AreEqual(1, Load($$"""{ "$schema": "https://example.com/hid.schema.json", "format": 1, "vendorId": 1, "devices": [ { "productId": 1, {{DEVICE}} } ] }""").Count);

    [TestMethod]
    public void AFileWithoutDevicesIsEmpty()
        => Assert.AreEqual(0, Load("""{ "vendorId": 1, "devices": [] }""").Count);

    [TestMethod]
    public void TheByteOrderMarkIsSkipped()
    {
        byte[] json = [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes($$"""{ "vendorId": 1, "devices": [ { "productId": 1, {{DEVICE}} } ] }""")];

        Assert.AreEqual(1, Load(json).Count);
    }

    [TestMethod]
    public void AFileIsLoadedWithItsPathAsSource()
    {
        string path = Path.Combine(Path.GetTempPath(), $"rgbnet-definitions-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, $$"""{ "vendorId": 1, "devices": [ { "productId": 1, {{DEVICE}} } ] }""");
            Assert.AreEqual(1, HidDeviceDefinitionsLoader.Load(path, ReadData).Count);

            File.WriteAllText(path, """{ "vendorId": 1, "devices": [ 1 ] }""");
            HidDefinitionError error = Assert.ThrowsExactly<HidDefinitionException>(() => HidDeviceDefinitionsLoader.Load(path, ReadData)).Error;

            Assert.AreEqual(path, error.Source);
            Assert.AreEqual($"{path}(1,31): A device has to be an object.", error.ToString());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public void TheLocationOfAnErrorCountsLinesAndCharacters()
    {
        const string LINE = """    { "productId": 1, "type": "Keyboard", "model": "Täst Köybörd", "mapping": "Keybord", "endpoint": "Wired" }""";

        HidDefinitionError error = LoadError($$"""
                                               {
                                                 "vendorId": 1,
                                                 "devices": [
                                               {{LINE}}
                                                 ]
                                               }
                                               """);

        Assert.AreEqual(4, error.Line);
        Assert.AreEqual(LINE.IndexOf("\"Keybord\"") + 1, error.Position);
    }

    [TestMethod]
    public void InvalidJsonKeepsTheErrorOfTheReader()
    {
        HidDefinitionException exception = Assert.ThrowsExactly<HidDefinitionException>(() => Load("{ \"vendorId\": 1,\n  \"devices\": [ x ] }"));

        Assert.IsInstanceOfType<JsonException>(exception.InnerException);
        Assert.AreEqual(2, exception.Error.Line);
        Assert.IsTrue(exception.Error.Position is 15 or 16, exception.Error.ToString()); // Depending on the error the reader points at or after the character
        Assert.IsFalse(exception.Error.Message.Contains("LineNumber"), exception.Error.Message);
    }

    [TestMethod]
    public void InvalidUtf8IsAnError()
    {
        // A file saved as Latin-1, 0xFC is 'ü'
        byte[] json = [.. "{ \"vendorId\": 1,\n  \"devices\": [ { \"productId\": 1, \"model\": \"F"u8, 0xFC, .. "r\" } ] }"u8];
        HidDefinitionError error = Assert.ThrowsExactly<HidDefinitionException>(() => Load(json)).Error;

        Assert.AreEqual((2, 45), (error.Line, error.Position));
        Assert.Contains("UTF-8", error.Message);
    }

    [TestMethod]
    [DataRow("""{ "vendorId": 1, "devices": [ { "productId": 1, "type": "Keyboard", "model": "\uD800", "mapping": "Keyboard", "endpoint": "Wired" } ] }""", 78)]
    [DataRow("""{ "vendorId": 1, "devices": [ { "productId": 1, "\uD800": 1 } ] }""", 49)]
    [DataRow("""{ "vendorId": "\uDC00", "devices": [] }""", 15)]
    [DataRow("""{ "vendorId": 1, "devices": [ { "productId": 1, "type": "Keyboard", "model": "Test", "mapping": "\uD800", "endpoint": "Wired" } ] }""", 97)]
    public void InvalidEscapesAreAnError(string json, int position)
    {
        HidDefinitionError error = LoadError(json);

        Assert.AreEqual((1, position), (error.Line, error.Position));
        Assert.Contains("\\u", error.Message);
    }

    [TestMethod]
    // The file
    [DataRow("""{ "vendorId": 1, "devices": [] } x""", "x", "is invalid after a single JSON value")]
    [DataRow("""[]""", "", "The definitions have to be an object.")]
    [DataRow("""{ "vendorId": 1 }""", "", "The definitions have no 'devices'.")]
    [DataRow("""{ "vendorId": 1, "device": [] }""", "\"device\"", "Unknown property 'device'.")]
    [DataRow("""{ "vendorId": 1, "vendorId": 2, "devices": [] }""", "\"vendorId\": 2", "The property 'vendorId' is defined more than once.")]
    [DataRow("""{ "vendorId": 1, "devices": {} }""", "{}", "'devices' has to be an array.")]
    [DataRow("""{ "vendorId": 1, "devices": [ 1 ] }""", "1 ]", "A device has to be an object.")]
    [DataRow("""{ "vendorId": "0xZZ", "devices": [] }""", "\"0xZZ\"", "'vendorId' has to be an integer from 0 to 65535")]
    // The devices
    [DataRow("""{ "devices": [ { "productId": 1, """ + DEVICE + """ } ] }""", "{ \"productId\"", "The device has no 'vendorId' and the file does not have one for all devices.")]
    [DataRow("""{ "vendorId": 1, "devices": [ {""" + DEVICE + """} ] }""", "{ \"type\"", "The device has no 'productId'.")]
    [DataRow("""{ "vendorId": 1, "devices": [ { "productId": 1, "model": "Test" } ] }""", "{ \"productId\"", "The device has no 'type'.")]
    [DataRow("""{ "vendorId": 1, "devices": [ { "productId": 1, "type": "Mouse" } ] }""", "{ \"productId\"", "The device has no 'model'.")]
    [DataRow("""{ "vendorId": 1, "devices": [ { "productId": 1, "productId": 2,""" + DEVICE + """} ] }""", "\"productId\": 2", "The property 'productId' is defined more than once.")]
    [DataRow("""{ "vendorId": 1, "devices": [ { "productId": 1,""" + DEVICE + """}, { "productId": 1,""" + DEVICE + """} ] }""", "1, \"type\"", "The device 0001:0001 is defined more than once.")]
    [DataRow("""{ "vendorId": 1, "devices": [ { "productId": 65536,""" + DEVICE + """} ] }""", "65536", "'productId' has to be an integer from 0 to 65535")]
    [DataRow("""{ "vendorId": 1, "devices": [ { "productId": "0x10000",""" + DEVICE + """} ] }""", "\"0x10000\"", "'productId' has to be an integer from 0 to 65535")]
    [DataRow("""{ "vendorId": 1, "devices": [ { "productId": "12",""" + DEVICE + """} ] }""", "\"12\"", "'productId' has to be an integer from 0 to 65535")]
    [DataRow("""{ "vendorId": 1, "devices": [ { "productId": -1,""" + DEVICE + """} ] }""", "-1", "'productId' has to be an integer from 0 to 65535")]
    [DataRow("""{ "vendorId": 1, "devices": [ { "productId": 1.5,""" + DEVICE + """} ] }""", "1.5", "'productId' has to be an integer from 0 to 65535")]
    [DataRow("""{ "vendorId": 1, "devices": [ { "productId": true,""" + DEVICE + """} ] }""", "true", "'productId' has to be an integer from 0 to 65535")]
    [DataRow("""{ "vendorId": 1, "devices": [ { "productId": 1, "type": "Keyboards", "model": "Test" } ] }""", "\"Keyboards\"", "'Keyboards' is not a device type. Valid types are: Keyboard, Mouse,")]
    [DataRow("""{ "vendorId": 1, "devices": [ { "productId": 1, "type": "keyboard", "model": "Test" } ] }""", "\"keyboard\"", "'keyboard' is not a device type.")]
    [DataRow("""{ "vendorId": 1, "devices": [ { "productId": 1, "type": "None", "model": "Test" } ] }""", "\"None\"", "'None' is not a device type.")]
    [DataRow("""{ "vendorId": 1, "devices": [ { "productId": 1, "type": "All", "model": "Test" } ] }""", "\"All\"", "'All' is not a device type.")]
    [DataRow("""{ "vendorId": 1, "devices": [ { "productId": 1, "type": "Keyboard, Mouse", "model": "Test" } ] }""", "\"Keyboard, Mouse\"", "is not a device type.")]
    [DataRow("""{ "vendorId": 1, "devices": [ { "productId": 1, "type": "1", "model": "Test" } ] }""", "\"1\"", "'1' is not a device type.")]
    [DataRow("""{ "vendorId": 1, "devices": [ { "productId": 1, "type": 1, "model": "Test" } ] }""", "1, \"model\"", "'type' has to be a string.")]
    [DataRow("""{ "vendorId": 1, "devices": [ { "productId": 1, "type": "Mouse", "model": " " } ] }""", "\" \"", "'model' cannot be empty.")]
    // The properties of the provider
    [DataRow("""{ "vendorId": 1, "devices": [ { "productId": 1, "type": "Mouse", "model": "Test", "endpoint": "Wired" } ] }""", "{ \"productId\"", "The device has no 'mapping'.")]
    [DataRow("""{ "vendorId": 1, "devices": [ { "productId": 1,""" + DEVICE + """, "colour": "red" } ] }""", "\"colour\"", "Unknown property 'colour'.")]
    [DataRow("""{ "vendorId": 1, "devices": [ { "productId": 1,""" + DEVICE + """, "extra": [] } ] }""", "[] }", "'extra' has to be a string, a number, a bool or an object.")]
    [DataRow("""{ "vendorId": 1, "devices": [ { "productId": 1,""" + DEVICE + """, "extra": {} } ] }""", "\"extra\"", "Unknown property 'extra'.")]
    // The format
    [DataRow("""{ "format": 2, "vendorId": 1, "devices": [] }""", "2,", "The definitions have the format 2, but this version of RGB.NET only reads format 1. Update RGB.NET to load them.")]
    [DataRow("""{ "format": 0, "vendorId": 1, "devices": [] }""", "0,", "'format' has to be 1.")]
    [DataRow("""{ "format": "1", "vendorId": 1, "devices": [] }""", "\"1\"", "'format' has to be 1.")]
    [DataRow("""{ "format": 1.5, "vendorId": 1, "devices": [] }""", "1.5", "'format' has to be 1.")]
    [DataRow("""{ "$schema": 1, "vendorId": 1, "devices": [] }""", "1, \"vendorId\"", "'$schema' has to be a string.")]
    [DataRow("""{ "vendorId": 1, "devices": [ { "productId": 1, "type": "Mouse", "model": "Test", "mapping": "Keybord", "endpoint": "Wired" } ] }""", "\"Keybord\"", "'Keybord' is not a known value of 'mapping'. Known values are: Keyboard, Mouse.")]
    [DataRow("""{ "vendorId": 1, "devices": [ { "productId": 1, "type": "Mouse", "model": "Test", "mapping": 1, "endpoint": "Wired" } ] }""", "1, \"endpoint\"", "'mapping' has to be a string.")]
    [DataRow("""{ "vendorId": 1, "devices": [ { "productId": 1, "type": "Mouse", "model": "Test", "mapping": "Mouse", "endpoint": "Wireless" } ] }""", "\"Wireless\"", "'Wireless' is not a valid value of 'endpoint'. Valid values are: Wired, Dongle.")]
    [DataRow("""{ "vendorId": 1, "devices": [ { "productId": 1, "type": "Mouse", "model": "Test", "mapping": "Mouse", "endpoint": "1" } ] }""", "\"1\"", "'1' is not a valid value of 'endpoint'.")]
    [DataRow("""{ "vendorId": 1, "devices": [ { "productId": 1,""" + DEVICE + """, "zones": "many" } ] }""", "\"many\"", "'zones' has to be an integer or a hex string like \"0x1F\".")]
    [DataRow("""{ "vendorId": 1, "devices": [ { "productId": 1,""" + DEVICE + """, "zones": "0x80000000" } ] }""", "\"0x80000000\"", "'zones' has to be an integer or a hex string like \"0x1F\".")]
    [DataRow("""{ "vendorId": 1, "devices": [ { "productId": 1,""" + DEVICE + """, "zones": 0 } ] }""", "0 }", "A device has at least one zone.")]
    public void ErrorsHaveTheirLocation(string json, string marker, string message)
    {
        HidDefinitionError error = LoadError(json);

        StringAssert.Contains(error.Message, message);
        Assert.AreEqual("test.json", error.Source);
        Assert.AreEqual(1, error.Line, error.ToString());
        Assert.AreEqual((marker.Length == 0 ? 0 : json.LastIndexOf(marker, StringComparison.Ordinal)) + 1, error.Position, error.ToString());
    }

    #endregion
}
