using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;

namespace RGB.NET.Rendering.Tests.Textures;

[TestClass]
public class GradientTextureTest
{
    // the color at an offset is (1, offset, 0, 0), so the sampled color tells the offset
    private static LinearGradient CreateOffsetGradient() => new(new GradientStop(0, new Color(1f, 0, 0, 0)), new GradientStop(1, new Color(1f, 1, 0, 0)));

    private static float SampleOffset(ITexture texture, float x, float y) => texture.Sample(new Rectangle(x, y, 0, 0)).R;

    [TestMethod]
    public void LinearGradientTextureSamplesTheCenter()
    {
        LinearGradientTexture texture = new(CreateOffsetGradient());

        Assert.AreEqual(0.25f, texture.Sample(new Rectangle(0, 0, 0.5f, 1)).R, 1E-6f);

        texture.StartPoint = new Point(0.5f, 0);
        texture.EndPoint = new Point(0.5f, 1);
        Assert.AreEqual(0.75f, SampleOffset(texture, 0.1f, 0.75f), 1E-6f);
    }

    [TestMethod]
    public void RadialGradientTextureReachesOneAtTheFarthestCorner()
    {
        RadialGradientTexture texture = new(CreateOffsetGradient());

        Assert.AreEqual(0, SampleOffset(texture, 0.5f, 0.5f), 1E-6f);
        Assert.AreEqual(1, SampleOffset(texture, 0, 0), 1E-6f);

        texture.Center = new Point(0, 0);
        Assert.AreEqual(1, SampleOffset(texture, 1, 1), 1E-6f);
        Assert.AreEqual(0.5f, SampleOffset(texture, 0.5f, 0.5f), 1E-6f);
    }

    [TestMethod]
    [DataRow(0.5f, 0.0f, 0.0f)]
    [DataRow(1.0f, 0.5f, 0.25f)]
    [DataRow(0.5f, 1.0f, 0.5f)]
    [DataRow(0.0f, 0.5f, 0.75f)]
    public void ConicalGradientTextureGoesClockwiseFromTheTop(float x, float y, float expected)
    {
        ConicalGradientTexture texture = new(CreateOffsetGradient());
        ConicalGradientTexture turned = new(CreateOffsetGradient(), new Point(0.5f, 0.5f), texture.Origin - (MathF.PI * 4));

        Assert.AreEqual(expected, SampleOffset(texture, x, y), 1E-5f);
        Assert.AreEqual(expected, SampleOffset(turned, x, y), 1E-5f);
    }

    [TestMethod]
    public void SamplingManyAreasGivesTheColorsOfSingleSamples()
    {
        GradientTexture[] textures =
        [
            new LinearGradientTexture(new RainbowGradient(), new Point(0.1f, 0.2f), new Point(0.9f, 0.7f)),
            new RadialGradientTexture(new RainbowGradient(), new Point(0.3f, 0.6f)),
            new ConicalGradientTexture(new RainbowGradient(), new Point(0.4f, 0.5f), 1.0f)
        ];

        // more than one chunk, spread over the texture
        Rectangle[] areas = new Rectangle[150];
        for (int i = 0; i < areas.Length; i++)
            areas[i] = new Rectangle(((i * 37) % 150) / 150.0f, ((i * 11) % 150) / 150.0f, 0.01f, 0.02f);

        foreach (GradientTexture texture in textures)
        {
            Color[] results = new Color[areas.Length];
            texture.Sample(areas, results);

            for (int i = 0; i < areas.Length; i++)
                Assert.AreEqual(texture.Sample(areas[i]), results[i], $"{texture.GetType().Name} area {i}");
        }
    }

    [TestMethod]
    public void SamplingManyAreasTakesTheColorsOfAChunkAtOnce()
    {
        RecordingGradient gradient = new();
        LinearGradientTexture texture = new(gradient);

        texture.Sample(new Rectangle[150], new Color[150]);

        Assert.AreEqual(0, gradient.GetColorCalls);
        Assert.AreEqual(3, gradient.GetColorsCalls);
    }

    [TestMethod]
    public void AdvanceForwardsToTheGradientOncePerFrame()
    {
        CountingGradient gradient = new();
        TextureBrush brush = new(new LinearGradientTexture(gradient));

        brush.Advance(TestTime.Frame(1));
        brush.Texture.Advance(TestTime.Frame(1));
        Assert.AreEqual(1, gradient.AdvanceCount);

        brush.Advance(TestTime.Frame(2));
        Assert.AreEqual(2, gradient.AdvanceCount);
    }

    [TestMethod]
    public void TextureBrushSamplesNormalizedAreas()
    {
        RecordingTexture texture = new();
        TextureBrush brush = new(texture);
        BrushContext context = new(new Rectangle(10, 20, 100, 50), TestTime.Frame(1));
        RenderTarget[] targets = [new(null, new Rectangle(10, 20, 10, 10)), new(null, new Rectangle(60, 45, 50, 25))];

        brush.Render(context, targets, new Color[2]);

        CollectionAssert.AreEqual(new[] { new Rectangle(0, 0, 0.1f, 0.2f), new Rectangle(0.5f, 0.5f, 0.5f, 0.5f) }, texture.Areas);
    }

    [TestMethod]
    public void TextureBrushSamplesTheProvidedNormalizedRectanglesAtOnce()
    {
        RecordingTexture texture = new();
        TextureBrush brush = new(texture);
        RenderTarget[] targets = new RenderTarget[100];
        Rectangle[] normalized = new Rectangle[100];
        for (int i = 0; i < normalized.Length; i++)
            normalized[i] = new Rectangle(i / 100.0f, 0, 0.01f, 1);

        brush.Render(new BrushContext(new Rectangle(0, 0, 10, 10), TestTime.Frame(1), normalized), targets, new Color[100]);

        Assert.AreEqual(1, texture.SampleCalls);
        CollectionAssert.AreEqual(normalized, texture.Areas);
    }

    [TestMethod]
    public void TextureBrushRendersMoreTargetsThanOneChunk()
    {
        TextureBrush brush = new(new LinearGradientTexture(CreateOffsetGradient()));
        RenderTarget[] targets = new RenderTarget[150];
        for (int i = 0; i < targets.Length; i++)
            targets[i] = new RenderTarget(null, new Rectangle(i, 0, 1, 1));

        Color[] results = new Color[150];
        brush.Render(new BrushContext(new Rectangle(0, 0, 150, 1), TestTime.Frame(1)), targets, results);

        for (int i = 0; i < results.Length; i++)
            Assert.AreEqual((i + 0.5f) / 150, results[i].R, 1E-5f);
    }

    [TestMethod]
    public void TextureBrushDrawsAGroup()
    {
        RGBSurface surface = new();
        TestDevice device = TestDevice.CreateRow(3);
        surface.Attach(device);
        _ = new ListLedGroup(surface, device.Leds) { Brush = new TextureBrush(new LinearGradientTexture(CreateOffsetGradient())) };

        surface.Update(UpdateFlags.SkipCommit);

        for (int i = 0; i < 3; i++)
            Assert.AreEqual((i + 0.5f) / 3, device.Leds[i].Color.R, 1E-5f);
    }

    private sealed class RecordingTexture : ITexture
    {
        public List<Rectangle> Areas { get; } = [];
        public int SampleCalls { get; private set; }

        public Color Sample(in Rectangle normalizedArea)
        {
            Areas.Add(normalizedArea);
            return default;
        }

        public void Sample(ReadOnlySpan<Rectangle> normalizedAreas, Span<Color> results)
        {
            SampleCalls++;
            foreach (Rectangle area in normalizedAreas)
                Areas.Add(area);
        }
    }

    private sealed class CountingGradient : Gradient
    {
        public int AdvanceCount { get; private set; }

        public override Color GetColor(float offset) => default;
        public override void Move(float offset) { }

        protected override void AdvanceCore(in FrameTime time) => AdvanceCount++;
    }

    private sealed class RecordingGradient : Gradient
    {
        public int GetColorCalls { get; private set; }
        public int GetColorsCalls { get; private set; }

        public override Color GetColor(float offset)
        {
            GetColorCalls++;
            return default;
        }

        public override void GetColors(ReadOnlySpan<float> offsets, Span<Color> results)
        {
            GetColorsCalls++;
            results[..offsets.Length].Clear();
        }

        public override void Move(float offset) { }
    }
}
