using System;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Core.Tests.Positioning;

[TestClass]
public class RotationTest
{
    [TestMethod]
    public void NegativeAnglesAreNormalized()
    {
        Assert.AreEqual(270, new Rotation(-90).Degrees);
        Assert.AreEqual(new Rotation(270), new Rotation(-90));
        Assert.AreEqual(new Rotation(270).GetHashCode(), new Rotation(-90).GetHashCode());
    }

    [TestMethod]
    public void FullCirclesAreNormalized()
    {
        Assert.AreEqual(0, new Rotation(360).Degrees);
        Assert.AreEqual(90, new Rotation(450).Degrees);
        Assert.AreEqual(new Rotation(0), new Rotation(-720));
    }

    [TestMethod]
    public void ZeroIsNeverNegative()
    {
        Assert.IsFalse(float.IsNegative(new Rotation(-0f).Degrees));
        Assert.IsFalse(float.IsNegative(new Rotation(-360).Degrees));
        Assert.AreEqual(0, new Rotation(-1E-8f).Degrees);
    }

    [TestMethod]
    public void Radians()
    {
        Assert.AreEqual(MathF.PI, new Rotation(180).Radians, 1E-6f);
        Assert.AreEqual(90, Rotation.FromRadians(MathF.PI / 2).Degrees, 1E-4f);
        Assert.AreEqual(270, Rotation.FromRadians(-MathF.PI / 2).Degrees, 1E-4f);
    }

    [TestMethod]
    public void IsCloseToWrapsAround()
    {
        Assert.IsTrue(new Rotation(359.99f).IsCloseTo(new Rotation(0.005f), 0.02f));
        Assert.IsFalse(new Rotation(359.9f).IsCloseTo(new Rotation(0.1f), 0.1f));
        Assert.IsTrue(new Rotation(10).IsCloseTo(new Rotation(10.05f), 0.1f));
    }

    [TestMethod]
    public void IsRotated()
    {
        Assert.IsFalse(new Rotation(0).IsRotated);
        Assert.IsFalse(new Rotation(360).IsRotated);
        Assert.IsTrue(new Rotation(-90).IsRotated);
    }

    [TestMethod]
    public void Operators()
    {
        Assert.AreEqual(new Rotation(10), new Rotation(350) + 20);
        Assert.AreEqual(new Rotation(350), new Rotation(10) - 20);
        Assert.AreEqual(new Rotation(0), new Rotation(90) / 0);
    }

    [TestMethod]
    public void ToStringTest() => Assert.AreEqual("[270°]", new Rotation(-90).ToString());

    [TestMethod]
    public void ToStringIsInvariantTest()
    {
        using TestCulture culture = new("de-DE");

        Assert.AreEqual("[22.5°]", new Rotation(22.5f).ToString());
    }

    [TestMethod]
    public void JsonWritesDegreesTest() => Assert.AreEqual("270", JsonSerializer.Serialize(new Rotation(-90)));

    [TestMethod]
    public void JsonReadTest()
    {
        Assert.AreEqual(new Rotation(90), JsonSerializer.Deserialize<Rotation>("450"));
        Assert.AreEqual(new Rotation(22.5f), JsonSerializer.Deserialize<Rotation>(JsonSerializer.Serialize(new Rotation(22.5f))));
        Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize<Rotation>("\"90\""));
        Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize<Rotation>("{\"Degrees\":90}"));
    }
}
