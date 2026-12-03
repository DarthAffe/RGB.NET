using System;
using System.Collections.Generic;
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
        string[] invalid = [null, "", ":", "RGB.NET", "RGB.NET:", ":serial:1"];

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
        Assert.ThrowsExactly<ArgumentNullException>(() => DeviceId.Parse(null));
    }

    #endregion
}
