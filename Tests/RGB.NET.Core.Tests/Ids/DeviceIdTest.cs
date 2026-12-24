using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Core.Tests.Ids;

[TestClass]
public class DeviceIdTest
{
    #region Construction

    [TestMethod]
    public void ConstructorTest()
    {
        DeviceId id = new("RGB.NET", "serial:1A2B3C");

        Assert.AreEqual("RGB.NET", id.Provider);
        Assert.AreEqual("serial:1A2B3C", id.HardwareKey);
    }

    [TestMethod]
    public void ConstructorValidationTest()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new DeviceId(null, "key"));
        Assert.ThrowsExactly<ArgumentNullException>(() => new DeviceId("RGB.NET", null));
        Assert.ThrowsExactly<ArgumentException>(() => new DeviceId("", "key"));
        Assert.ThrowsExactly<ArgumentException>(() => new DeviceId("RGB.NET", ""));
        Assert.ThrowsExactly<ArgumentException>(() => new DeviceId("RGB:NET", "key"));
        Assert.ThrowsExactly<ArgumentException>(() => new DeviceId("  ", "key"));
        Assert.ThrowsExactly<ArgumentException>(() => new DeviceId("RGB.NET", " \t"));
        Assert.ThrowsExactly<ArgumentException>(() => new DeviceId("RGB\0NET", "key"));
        Assert.ThrowsExactly<ArgumentException>(() => new DeviceId("RGB.NET", "key\n"));
        Assert.ThrowsExactly<ArgumentException>(() => new DeviceId("RGB.NET", "key\u0085"));
    }

    [TestMethod]
    [DataRow("serial:1A2B3C", true)]
    [DataRow("a: b/ö", true)]
    [DataRow(null, false)]
    [DataRow("", false)]
    [DataRow(" ", false)]
    [DataRow("key\0", false)]
    [DataRow("\u001Fkey", false)]
    [DataRow("k\u007Fey", false)]
    [DataRow("key\u009F", false)]
    public void IsValidHardwareKeyTest(string value, bool expected) => Assert.AreEqual(expected, DeviceId.IsValidHardwareKey(value));

    [TestMethod]
    public void RemoveControlCharactersTest()
    {
        Assert.AreEqual("a key", DeviceId.RemoveControlCharacters("a key"));
        Assert.AreEqual("a key", DeviceId.RemoveControlCharacters("\0a\u001F k\u007Fey\u009F\n"));
        Assert.AreEqual("", DeviceId.RemoveControlCharacters("\u0001"));
        Assert.ThrowsExactly<ArgumentNullException>(() => DeviceId.RemoveControlCharacters(null));
    }

    #endregion

    #region Equality

    [TestMethod]
    public void EqualityTest()
    {
        Assert.AreEqual(new DeviceId("RGB.NET", "serial:1"), new DeviceId("RGB.NET", "serial:1"));
        Assert.AreEqual(new DeviceId("RGB.NET", "serial:1").GetHashCode(), new DeviceId("RGB.NET", "serial:1").GetHashCode());
        Assert.IsTrue(new DeviceId("RGB.NET", "serial:1") == new DeviceId("RGB.NET", "serial:1"));
    }

    [TestMethod]
    public void InequalityTest()
    {
        Assert.AreNotEqual(new DeviceId("RGB.NET", "serial:1"), new DeviceId("RGB.NET", "serial:2"));
        Assert.AreNotEqual(new DeviceId("RGB.NET", "serial:1"), new DeviceId("Test", "serial:1"));
        Assert.IsTrue(new DeviceId("RGB.NET", "serial:1") != new DeviceId("Test", "serial:1"));
    }

    [TestMethod]
    public void EqualityIsOrdinalTest()
    {
        Assert.AreNotEqual(new DeviceId("RGB.NET", "serial:abc"), new DeviceId("RGB.NET", "serial:ABC"));
        Assert.AreNotEqual(new DeviceId("rgb.net", "serial:1"), new DeviceId("RGB.NET", "serial:1"));
    }

    [TestMethod]
    public void WorksAsDictionaryKeyTest()
    {
        Dictionary<DeviceId, int> settings = new() { [new DeviceId("RGB.NET", "serial:1")] = 42 };

        Assert.AreEqual(42, settings[DeviceId.Parse("RGB.NET:serial:1")]);
    }

    #endregion

    #region Formatting

    [TestMethod]
    public void ToStringTest() => Assert.AreEqual("RGB.NET:serial:1A2B3C", new DeviceId("RGB.NET", "serial:1A2B3C").ToString());

    [TestMethod]
    public void InterpolationTest() => Assert.AreEqual("Id RGB.NET:serial:1A2B3C", $"Id {new DeviceId("RGB.NET", "serial:1A2B3C")}");

    [TestMethod]
    public void ToStringFormatTest()
    {
        DeviceId id = new("RGB.NET", "serial:1");

        Assert.AreEqual("RGB.NET:serial:1", id.ToString(null));
        Assert.AreEqual("RGB.NET:serial:1", id.ToString("G"));
        Assert.ThrowsExactly<FormatException>(() => id.ToString("X"));
    }

    [TestMethod]
    public void TryFormatTest()
    {
        DeviceId id = new("RGB.NET", "serial:1");
        Span<char> buffer = stackalloc char[32];

        Assert.IsTrue(id.TryFormat(buffer, out int charsWritten));
        Assert.AreEqual("RGB.NET:serial:1", buffer[..charsWritten].ToString());
        Assert.IsFalse(id.TryFormat(buffer[..8], out _));
    }

    #endregion

    #region Parsing

    [TestMethod]
    public void ParseTest()
    {
        DeviceId id = DeviceId.Parse("RGB.NET:serial:1A2B3C");

        Assert.AreEqual("RGB.NET", id.Provider);
        Assert.AreEqual("serial:1A2B3C", id.HardwareKey);
    }

    [TestMethod]
    public void ParseKeyWithSeparatorsTest()
    {
        DeviceId id = DeviceId.Parse("Test:address:192.168.0.5:6742");

        Assert.AreEqual("Test", id.Provider);
        Assert.AreEqual("address:192.168.0.5:6742", id.HardwareKey);
    }

    [TestMethod]
    public void ParseKeyWithoutKindTest()
    {
        DeviceId id = DeviceId.Parse("Debug:1");

        Assert.AreEqual("Debug", id.Provider);
        Assert.AreEqual("1", id.HardwareKey);
    }

    [TestMethod]
    public void RoundTripTest()
    {
        DeviceId[] ids =
        [
            new("RGB.NET", "serial:1A2B3C"),
            new("Test", "address:192.168.0.5:6742"),
            new("Test", @"hid:\\?\hid#vid_1234&pid_5678#7&1b2c3d4e&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}"),
            new("Test", "mac:AA:BB:CC:DD:EE:FF"),
            new("Debug", " spaced key "),
            new("Test", ":")
        ];

        foreach (DeviceId id in ids)
            Assert.AreEqual(id, DeviceId.Parse(id.ToString()), $"{id} does not round-trip");
    }

    [TestMethod]
    public void TryParseInvalidTest()
    {
        string[] invalid = [null, "", ":", "RGB.NET", "RGB.NET:", ":serial:1", " :serial:1", "RGB.NET: ", "RGB\tNET:serial:1", "RGB.NET:serial:1\r\n"];

        foreach (string value in invalid)
        {
            Assert.IsFalse(DeviceId.TryParse(value, out DeviceId id), $"'{value}' was parsed");
            Assert.AreEqual(default, id, $"'{value}' did not result in default");
        }
    }

    [TestMethod]
    public void ParseInvalidTest()
    {
        Assert.ThrowsExactly<FormatException>(() => DeviceId.Parse("RGB.NET"));
        Assert.ThrowsExactly<FormatException>(() => DeviceId.Parse("RGB.NET:"));
        Assert.ThrowsExactly<FormatException>(() => DeviceId.Parse("RGB.NET:\0".AsSpan()));
        Assert.ThrowsExactly<ArgumentNullException>(() => DeviceId.Parse((string)null));
    }

    [TestMethod]
    public void ParseSpanTest() => Assert.AreEqual(new DeviceId("RGB.NET", "serial:1"), DeviceId.Parse("xRGB.NET:serial:1x".AsSpan()[1..^1]));

    [TestMethod]
    public void ParseGenericTest() => Assert.AreEqual(new DeviceId("RGB.NET", "serial:1"), ParseGeneric<DeviceId>("RGB.NET:serial:1"));

    private static T ParseGeneric<T>(string s)
        where T : ISpanParsable<T>
        => T.Parse(s.AsSpan(), CultureInfo.InvariantCulture);

    #endregion

    #region Json

    [TestMethod]
    public void JsonWritesStringTest() => Assert.AreEqual("\"RGB.NET:serial:1\"", JsonSerializer.Serialize(new DeviceId("RGB.NET", "serial:1")));

    [TestMethod]
    public void JsonRoundTripTest()
    {
        DeviceId[] ids =
        [
            new("RGB.NET", "serial:1A2B3C"),
            new("Test", @"hid:\\?\hid#vid_1234&pid_5678#7&1b2c3d4e&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}"),
            new("Debug", " spaced key "),
            new("Test", ":")
        ];

        foreach (DeviceId id in ids)
            Assert.AreEqual(id, JsonSerializer.Deserialize<DeviceId>(JsonSerializer.Serialize(id)), $"{id} does not round-trip");
    }

    [TestMethod]
    public void JsonDictionaryKeyTest()
    {
        Dictionary<DeviceId, int> settings = new() { [new DeviceId("RGB.NET", "serial:1")] = 1, [new DeviceId("Test", "address:192.168.0.5:6742")] = 2 };

        string json = JsonSerializer.Serialize(settings);
        Dictionary<DeviceId, int> read = JsonSerializer.Deserialize<Dictionary<DeviceId, int>>(json);

        Assert.AreEqual("{\"RGB.NET:serial:1\":1,\"Test:address:192.168.0.5:6742\":2}", json);
        Assert.HasCount(2, read);
        Assert.AreEqual(1, read[new DeviceId("RGB.NET", "serial:1")]);
        Assert.AreEqual(2, read[new DeviceId("Test", "address:192.168.0.5:6742")]);
    }

    [TestMethod]
    public void JsonDefaultTest()
    {
        Assert.AreEqual("null", JsonSerializer.Serialize(default(DeviceId)));
        Assert.AreEqual(default, JsonSerializer.Deserialize<DeviceId>("null"));
        Assert.IsNull(JsonSerializer.Deserialize<DeviceId?>("null"));
        Assert.AreEqual(new DeviceId("RGB.NET", "serial:1"), JsonSerializer.Deserialize<DeviceId?>("\"RGB.NET:serial:1\""));
    }

    [TestMethod]
    public void JsonDefaultAsKeyThrowsTest()
        => Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Serialize(new Dictionary<DeviceId, int> { [default] = 1 }));

    [TestMethod]
    public void JsonInvalidTest()
    {
        string[] invalid = ["\"RGB.NET\"", "\"RGB.NET:\"", "\"RGB.NET:\\u0000\"", "42", "{}", "[]"];

        foreach (string json in invalid)
            Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize<DeviceId>(json), json);

        Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize<Dictionary<DeviceId, int>>("{\"RGB.NET\":1}"));
    }

    #endregion
}
