using System;
using System.Collections.Generic;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Core.Tests.Ids;

[TestClass]
public class UsbIdTest
{
    [TestMethod]
    public void ToStringIsFourHexDigitsEach()
    {
        Assert.AreEqual("1532:0257", new UsbId(0x1532, 0x0257).ToString());
        Assert.AreEqual("046D:C33C", new UsbId(0x046D, 0xC33C).ToString());
        Assert.AreEqual("0000:FFFF", new UsbId(0, 0xFFFF).ToString());
        Assert.AreEqual("1532:0257", new UsbId(0x1532, 0x0257).ToString("G", null));
        Assert.ThrowsExactly<FormatException>(() => new UsbId(1, 2).ToString("X", null));
    }

    [TestMethod]
    public void TryFormatWritesTheString()
    {
        Span<char> buffer = stackalloc char[9];
        Assert.IsTrue(new UsbId(0x046D, 0xC33C).TryFormat(buffer, out int written));
        Assert.AreEqual("046D:C33C", buffer[..written].ToString());
        Assert.IsFalse(new UsbId(0x046D, 0xC33C).TryFormat(stackalloc char[8], out _));
    }

    [TestMethod]
    [DataRow("1532:0257", 0x1532, 0x0257)]
    [DataRow("046d:c33c", 0x046D, 0xC33C)]
    [DataRow("FFFF:0000", 0xFFFF, 0)]
    public void ValidIdsAreParsed(string value, int vendorId, int productId)
    {
        UsbId expected = new((ushort)vendorId, (ushort)productId);

        Assert.AreEqual(expected, UsbId.Parse(value));
        Assert.AreEqual(expected, UsbId.Parse(value.AsSpan()));
        Assert.IsTrue(UsbId.TryParse(value, out UsbId parsed));
        Assert.AreEqual(expected, parsed);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("1532")]
    [DataRow("1532:257")]
    [DataRow("1532:00257")]
    [DataRow("1532-0257")]
    [DataRow("0x15:0257")]
    [DataRow(" 532:0257")]
    [DataRow("1532:025 ")]
    [DataRow("-532:0257")]
    [DataRow("+532:0257")]
    [DataRow("15G2:0257")]
    public void InvalidIdsAreNotParsed(string value)
    {
        Assert.IsFalse(UsbId.TryParse(value, out UsbId parsed));
        Assert.AreEqual(default, parsed);
        Assert.ThrowsExactly<FormatException>(() => UsbId.Parse(value));
    }

    [TestMethod]
    public void NullIsNotParsed()
    {
        Assert.IsFalse(UsbId.TryParse((string)null, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => UsbId.Parse((string)null));
    }

    [TestMethod]
    public void FromChecksTheRange()
    {
        Assert.AreEqual(new UsbId(0x1532, 0x0257), UsbId.From(0x1532, 0x0257));
        Assert.AreEqual(new UsbId(0xFFFF, 0), UsbId.From(0xFFFF, 0));
        Assert.IsNull(UsbId.From(0x10000, 1));
        Assert.IsNull(UsbId.From(1, -1));
    }

    [TestMethod]
    public void JsonUsesTheString()
    {
        UsbId id = new(0x1532, 0x0257);

        Assert.AreEqual("\"1532:0257\"", JsonSerializer.Serialize(id));
        Assert.AreEqual(id, JsonSerializer.Deserialize<UsbId>("\"1532:0257\""));
        Assert.AreEqual("null", JsonSerializer.Serialize<UsbId?>(null));
        Assert.IsNull(JsonSerializer.Deserialize<UsbId?>("null"));
        Assert.AreEqual(id, JsonSerializer.Deserialize<UsbId?>("\"1532:0257\""));

        Dictionary<UsbId, int> dictionary = new() { [id] = 1 };
        string json = JsonSerializer.Serialize(dictionary);
        Assert.AreEqual("{\"1532:0257\":1}", json);
        Assert.AreEqual(1, JsonSerializer.Deserialize<Dictionary<UsbId, int>>(json)![id]);
    }

    [TestMethod]
    public void InvalidJsonThrows()
    {
        Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize<UsbId>("\"1532\""));
        Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize<UsbId>("5426"));
        Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize<UsbId>("null"));
        Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize<Dictionary<UsbId, int>>("{\"x\":1}"));
    }
}
