using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Rendering.Tests.Textures;

[TestClass]
public class NoiseTest
{
    private static INoise Create(string noise, int seed = 0) => noise == "Value" ? new ValueNoise(seed) : new PerlinNoise(seed);

    [TestMethod]
    [DataRow("Value", 0, 0)]
    [DataRow("Perlin", 0, 0)]
    [DataRow("Value", 211680, -73100)]
    [DataRow("Perlin", int.MaxValue, int.MinValue)]
    public void GetValuesMatchesGetValue(string name, int cellX, int cellY)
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
        noise.GetValues(cellX, cellY, x, y, results);

        for (int i = 0; i < x.Length; i++)
            Assert.AreEqual(noise.GetValue(cellX, cellY, x[i], y[i]), results[i], $"({x[i]}, {y[i]})");
    }

    [TestMethod]
    [DataRow("Value")]
    [DataRow("Perlin")]
    public void TheCellIsAddedToTheLocation(string name)
    {
        INoise noise = Create(name, 7);

        for (int cell = -5; cell <= 5; cell++)
        {
            Assert.AreEqual(noise.GetValue(0, 0, cell + 0.25f, 1.5f - cell), noise.GetValue(cell, -cell, 0.25f, 1.5f), $"cell {cell}");
            Assert.AreEqual(noise.GetValue(0, 0, 2.75f, 0.5f), noise.GetValue(cell, cell, 2.75f - cell, 0.5f - cell), $"cell {cell}");
        }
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
            float value = noise.GetValue(0, 0, random.NextSingle() * 300, random.NextSingle() * 300);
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
            Assert.AreEqual(noise.GetValue(0, 0, x, 1.3f), noise.GetValue(0, 0, x + 0.001f, 1.3f), 0.01f, $"x {x}");
    }

    [TestMethod]
    [DataRow("Value")]
    [DataRow("Perlin")]
    public void SeedChangesThePattern(string name)
    {
        Assert.AreEqual(Create(name, 3).GetValue(0, 0, 1.5f, 2.5f), Create(name, 3).GetValue(0, 0, 1.5f, 2.5f));
        Assert.AreNotEqual(Create(name, 3).GetValue(0, 0, 1.5f, 2.5f), Create(name, 4).GetValue(0, 0, 1.5f, 2.5f));
    }

    [TestMethod]
    [DataRow("Value")]
    [DataRow("Perlin")]
    [DataRow("Custom")]
    public void ShortSpansThrow(string name)
    {
        INoise noise = name == "Custom" ? new ConstantNoise(0.5f) : Create(name);

        Assert.ThrowsExactly<ArgumentException>(() => noise.GetValues(0, 0, new float[2], new float[1], new float[2]));
        Assert.ThrowsExactly<ArgumentException>(() => noise.GetValues(0, 0, new float[2], new float[2], new float[1]));
    }

    [TestMethod]
    public void DefaultGetValuesCallsGetValue()
    {
        INoise noise = new ConstantNoise(0.25f);
        float[] results = new float[3];

        noise.GetValues(10, 20, [1, 2, 3], [4, 5, 6], results);

        CollectionAssert.AreEqual(new[] { 0.25f, 0.25f, 0.25f }, results);
        CollectionAssert.AreEqual(new[] { (11.0, 24.0), (12.0, 25.0), (13.0, 26.0) }, ((ConstantNoise)noise).Locations);
    }
}

/// <summary>
/// A noise that is the same everywhere and records where it is taken, with the cell added.
/// </summary>
internal sealed class ConstantNoise(float value) : INoise
{
    public List<(double X, double Y)> Locations { get; } = [];

    public float GetValue(int cellX, int cellY, float x, float y)
    {
        Locations.Add((cellX + (double)x, cellY + (double)y));
        return value;
    }
}
