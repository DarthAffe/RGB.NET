using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;

namespace RGB.NET.Rendering.Tests.Blending;

[TestClass]
public class ColorBlendTest
{
    private static readonly Color BACKGROUND = new(1, 0.5f, 0.2f, 0);
    private static readonly Color FOREGROUND = new(1, 0.3f, 0.9f, 0.4f);
    private static readonly Color[] DESTINATIONS = [BACKGROUND, Color.Transparent, new(0.5f, 0.1f, 0.6f, 0.9f), new(1f, 1, 1, 1)];
    private static readonly Color[] SOURCES = [FOREGROUND, FOREGROUND.WithAlpha(0), new(0.3f, 0.8f, 0.2f, 0.5f), new(1f, 0, 0, 0)];
    private static readonly Color RED = new(1f, 1, 0, 0);
    private static readonly Color GREEN = new(1f, 0, 1, 0);
    private static readonly Color BLUE = new(1f, 0, 0, 1);

    private static Color Blend(BlendMode mode, Color destination, Color source)
    {
        ColorBlend.Apply(mode, ref destination, source);
        return destination;
    }

    [TestMethod]
    [DataRow(BlendMode.Add, 0.8f, 1.0f, 0.4f)]
    [DataRow(BlendMode.Multiply, 0.15f, 0.18f, 0.0f)]
    [DataRow(BlendMode.Screen, 0.65f, 0.92f, 0.4f)]
    [DataRow(BlendMode.Lighten, 0.5f, 0.9f, 0.4f)]
    [DataRow(BlendMode.Darken, 0.3f, 0.2f, 0.0f)]
    public void OpaqueColorsAreMixed(BlendMode mode, float r, float g, float b)
        => ColorAssert.AreClose(new Color(1, r, g, b), Blend(mode, BACKGROUND, FOREGROUND));

    [TestMethod]
    public void NormalIsSourceOver()
    {
        Color background = new(0.8f, 0.1f, 0.2f, 0.3f);
        Color foreground = new(0.4f, 0.9f, 0.6f, 0.0f);

        ColorAssert.AreClose(Color.Blend(background, foreground), Blend(BlendMode.Normal, background, foreground));
    }

    [TestMethod]
    public void ReplaceOverwritesIncludingAlpha()
    {
        Color foreground = new(0.5f, 1, 0, 0);
        Assert.AreEqual(foreground, Blend(BlendMode.Replace, new Color(1f, 1, 1, 1), foreground));
        Assert.AreEqual(Color.Transparent, Blend(BlendMode.Replace, BACKGROUND, Color.Transparent));
    }

    [TestMethod]
    public void SourceAlphaWeightsTheMixedColor()
        => ColorAssert.AreClose(new Color(1, 0.325f, 0.19f, 0.0f), Blend(BlendMode.Multiply, BACKGROUND, FOREGROUND.WithAlpha(0.5f)));

    [TestMethod]
    [DataRow(BlendMode.Add)]
    [DataRow(BlendMode.Multiply)]
    [DataRow(BlendMode.Screen)]
    [DataRow(BlendMode.Lighten)]
    [DataRow(BlendMode.Darken)]
    public void TransparentDestinationShowsSource(BlendMode mode)
        => ColorAssert.AreClose(FOREGROUND, Blend(mode, Color.Transparent, FOREGROUND));

    [TestMethod]
    [DataRow(BlendMode.Normal)]
    [DataRow(BlendMode.Add)]
    [DataRow(BlendMode.Multiply)]
    [DataRow(BlendMode.Screen)]
    [DataRow(BlendMode.Lighten)]
    [DataRow(BlendMode.Darken)]
    public void TransparentSourceKeepsDestination(BlendMode mode)
        => Assert.AreEqual(BACKGROUND, Blend(mode, BACKGROUND, FOREGROUND.WithAlpha(0)));

    [TestMethod]
    public void InvalidModeThrows()
        => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Blend((BlendMode)42, BACKGROUND, FOREGROUND));

    [TestMethod]
    [DataRow(BlendMode.Normal)]
    [DataRow(BlendMode.Replace)]
    [DataRow(BlendMode.Add)]
    [DataRow(BlendMode.Multiply)]
    [DataRow(BlendMode.Screen)]
    [DataRow(BlendMode.Lighten)]
    [DataRow(BlendMode.Darken)]
    public void SpansBlendLikeSingleColors(BlendMode mode)
    {
        Color[] destination = [.. DESTINATIONS];
        ColorBlend.Apply(mode, destination, SOURCES);

        for (int i = 0; i < destination.Length; i++)
            Assert.AreEqual(Blend(mode, DESTINATIONS[i], SOURCES[i]), destination[i], $"Index {i}");
    }

    [TestMethod]
    [DataRow(BlendMode.Normal)]
    [DataRow(BlendMode.Replace)]
    [DataRow(BlendMode.Add)]
    [DataRow(BlendMode.Multiply)]
    [DataRow(BlendMode.Screen)]
    [DataRow(BlendMode.Lighten)]
    [DataRow(BlendMode.Darken)]
    public void IndicesBlendLikeSingleColors(BlendMode mode)
    {
        int[] indices = [3, 0, 2];
        Color[] destination = [.. DESTINATIONS];
        ColorBlend.Apply(mode, destination, indices, SOURCES.AsSpan(0, 3));

        Assert.AreEqual(Blend(mode, DESTINATIONS[3], SOURCES[0]), destination[3]);
        Assert.AreEqual(Blend(mode, DESTINATIONS[0], SOURCES[1]), destination[0]);
        Assert.AreEqual(Blend(mode, DESTINATIONS[2], SOURCES[2]), destination[2]);
        Assert.AreEqual(DESTINATIONS[1], destination[1]);
    }

    [TestMethod]
    public void NormalWithOpaqueSpansReplaces()
    {
        // odd length, so the last color isn't part of a vector
        Color[] sources = [new(1f, 0.1f, 0.2f, 0.3f), new(1f, 0.4f, 0.5f, 0.6f), new(1f, 0.7f, 0.8f, 0.9f), new(1f, 1, 0, 0), new(1f, 0, 0, 1)];
        Color[] destination = [.. DESTINATIONS, BACKGROUND];

        ColorBlend.Apply(BlendMode.Normal, destination, sources);

        CollectionAssert.AreEqual(sources, destination);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(3)]
    [DataRow(4)]
    public void NormalWithOneTranslucentColorStillBlends(int translucentIndex)
    {
        Color[] sources = [new(1f, 0.1f, 0.2f, 0.3f), new(1f, 0.4f, 0.5f, 0.6f), new(1f, 0.7f, 0.8f, 0.9f), new(1f, 1, 0, 0), new(1f, 0, 0, 1)];
        sources[translucentIndex] = sources[translucentIndex].WithAlpha(0.5f);
        Color[] destinations = [.. DESTINATIONS, BACKGROUND];

        Color[] destination = [.. destinations];
        ColorBlend.Apply(BlendMode.Normal, destination, sources);

        Color[] indexed = [.. destinations];
        ColorBlend.Apply(BlendMode.Normal, indexed, [0, 1, 2, 3, 4], sources);

        for (int i = 0; i < sources.Length; i++)
        {
            Assert.AreEqual(Blend(BlendMode.Normal, destinations[i], sources[i]), destination[i], $"Index {i}");
            Assert.AreEqual(Blend(BlendMode.Normal, destinations[i], sources[i]), indexed[i], $"Indexed {i}");
        }
    }

    [TestMethod]
    public void NormalWithOpaqueColorsAtIndicesReplaces()
    {
        Color[] destination = [.. DESTINATIONS];
        ColorBlend.Apply(BlendMode.Normal, destination, [3, 0, 2], [RED, GREEN, BLUE]);

        CollectionAssert.AreEqual(new[] { GREEN, DESTINATIONS[1], BLUE, RED }, destination);
    }

    [TestMethod]
    public void ShorterDestinationThrows()
        => Assert.ThrowsExactly<ArgumentException>(() => ColorBlend.Apply(BlendMode.Normal, new Color[1], SOURCES));

    [TestMethod]
    public void InvalidModeThrowsForSpans()
        => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ColorBlend.Apply((BlendMode)42, new Color[1], new Color[1]));
}
