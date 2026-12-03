using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Rendering.Tests.Textures;

[TestClass]
public class NoiseTest
{
    private static INoise Create(string noise, int seed = 0) => noise == "Value" ? new ValueNoise(seed) : new PerlinNoise(seed);

    [TestMethod]
    [DataRow("Value")]
    [DataRow("Perlin")]
    public void GetValuesMatchesGetValue(string name)
    {
        INoise noise = Create(name, 7);

        // Not a multiple of the vector size, negative, on grid points and far away
        Random random = new(1);
        float[] x = new float[37];
        float[] y = new float[37];
        for (int i = 0; i < x.Length; i++)
        {
            x[i] = (random.NextSingle() * 200) - 100;
            y[i] = (random.NextSingle() * 200) - 100;
        }

        x[0] = 0; y[0] = 0;
        x[1] = -3; y[1] = 5;
        x[2] = 12345.678f; y[2] = -9876.5f;

        float[] results = new float[x.Length];
        noise.GetValues(x, y, results);

        for (int i = 0; i < x.Length; i++)
            Assert.AreEqual(noise.GetValue(x[i], y[i]), results[i], $"({x[i]}, {y[i]})");
    }

    [TestMethod]
    [DataRow("Value")]
    [DataRow("Perlin")]
    public void ValuesAverageHalfAndStayMostlyInRange(string name)
    {
        INoise noise = Create(name);

        Random random = new(2);
        List<float> values = [];
        double sum = 0;
        for (int i = 0; i < 20000; i++)
        {
            float value = noise.GetValue(random.NextSingle() * 300, random.NextSingle() * 300);
            values.Add(value);
            sum += value;
        }

        values.Sort();
        Assert.AreEqual(0.5, sum / values.Count, 0.03);
        Assert.IsGreaterThanOrEqualTo(0, values[values.Count / 100]);
        Assert.IsLessThanOrEqualTo(1, values[values.Count - (values.Count / 100)]);
    }

    [TestMethod]
    [DataRow("Value")]
    [DataRow("Perlin")]
    public void ValuesAreSmooth(string name)
    {
        INoise noise = Create(name);

        for (float x = 0; x < 10; x += 0.37f)
            Assert.AreEqual(noise.GetValue(x, 1.3f), noise.GetValue(x + 0.001f, 1.3f), 0.01f, $"x {x}");
    }

    [TestMethod]
    [DataRow("Value")]
    [DataRow("Perlin")]
    public void SeedChangesThePattern(string name)
    {
        Assert.AreEqual(Create(name, 3).GetValue(1.5f, 2.5f), Create(name, 3).GetValue(1.5f, 2.5f));
        Assert.AreNotEqual(Create(name, 3).GetValue(1.5f, 2.5f), Create(name, 4).GetValue(1.5f, 2.5f));
    }

    [TestMethod]
    [DataRow("Value")]
    [DataRow("Perlin")]
    [DataRow("Custom")]
    public void ShortSpansThrow(string name)
    {
        INoise noise = name == "Custom" ? new ConstantNoise(0.5f) : Create(name);

        Assert.ThrowsExactly<ArgumentException>(() => noise.GetValues(new float[2], new float[1], new float[2]));
        Assert.ThrowsExactly<ArgumentException>(() => noise.GetValues(new float[2], new float[2], new float[1]));
    }

    [TestMethod]
    public void DefaultGetValuesCallsGetValue()
    {
        INoise noise = new ConstantNoise(0.25f);
        float[] results = new float[3];

        noise.GetValues([1, 2, 3], [4, 5, 6], results);

        CollectionAssert.AreEqual(new[] { 0.25f, 0.25f, 0.25f }, results);
    }
}

/// <summary>
/// A noise that is the same everywhere and records where it is taken.
/// </summary>
internal sealed class ConstantNoise(float value) : INoise
{
    public List<(float X, float Y)> Locations { get; } = [];

    public float GetValue(float x, float y)
    {
        Locations.Add((x, y));
        return value;
    }
}
