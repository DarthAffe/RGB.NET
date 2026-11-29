using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;

namespace RGB.NET.Rendering.Tests.Blending;

[TestClass]
public class ColorBlendTest
{
    private static readonly Color BACKGROUND = new(1, 0.5f, 0.2f, 0);
    private static readonly Color FOREGROUND = new(1, 0.3f, 0.9f, 0.4f);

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
}
