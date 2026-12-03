using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;

namespace RGB.NET.Rendering.Tests.Textures;

[TestClass]
public class NoiseTextureTest
{
    private static readonly Color RED = new(1f, 1, 0, 0);
    private static readonly Color BLUE = new(1f, 0, 0, 1);

    private static FrameTime Frame(long frameNumber, double deltaSeconds) => new(frameNumber, TimeSpan.FromSeconds(deltaSeconds), TimeSpan.Zero);

    private static Rectangle[] CreateGrid(int columns, int rows)
    {
        Rectangle[] areas = new Rectangle[columns * rows];
        for (int y = 0; y < rows; y++)
            for (int x = 0; x < columns; x++)
                areas[(y * columns) + x] = new Rectangle(x / (float)columns, y / (float)rows, 1.0f / columns, 1.0f / rows);

        return areas;
    }

    [TestMethod]
    [DataRow("Value", 1)]
    [DataRow("Value", 3)]
    [DataRow("Perlin", 3)]
    [DataRow("Perlin", NoiseTexture.MAX_OCTAVES)]
    public void SpanSampleMatchesSingleSample(string name, int octaves)
    {
        INoise noise = name == "Value" ? new ValueNoise(5) : new PerlinNoise(5);
        IGradient[] gradients = [new RainbowGradient(), new LinearGradient(new GradientStop(0, RED), new GradientStop(1, BLUE))];

        foreach (IGradient gradient in gradients)
        {
            NoiseTexture texture = new(gradient, noise) { Octaves = octaves, Scale = new Scale(11, 3) };
            texture.Advance(Frame(1, 1.7));

            // more than one chunk of 64
            Rectangle[] areas = CreateGrid(22, 7);
            Color[] results = new Color[areas.Length];
            ((ITexture)texture).Sample(areas, results);

            for (int i = 0; i < areas.Length; i++)
                Assert.AreEqual(texture.Sample(areas[i]), results[i], $"{gradient.GetType().Name} area {i}");
        }
    }

    [TestMethod]
    public void NoiseIsSpreadByTheContrast()
    {
        LinearGradient gradient = new(new GradientStop(0, RED), new GradientStop(1, BLUE));
        NoiseTexture texture = new(gradient, new ConstantNoise(0.6f)) { Contrast = 2 };

        ColorAssert.AreClose(gradient.GetColor(0.7f), texture.Sample(new Rectangle(0, 0, 1, 1)));

        Color[] results = new Color[1];
        ((ITexture)texture).Sample([new Rectangle(0, 0, 1, 1)], results);
        ColorAssert.AreClose(gradient.GetColor(0.7f), results[0]);
    }

    [TestMethod]
    public void ScaleSetsTheNoiseCellsAcrossTheTexture()
    {
        ConstantNoise noise = new(0.5f);
        NoiseTexture texture = new(new RainbowGradient(), noise) { Scale = new Scale(4, 2), Octaves = 2 };

        texture.Sample(new Rectangle(0.25f, 0, 0.5f, 0.5f));

        // the center (0.5, 0.25), the second octave at twice the frequency
        Assert.AreEqual((2f, 0.5f), noise.Locations[0]);
        Assert.AreEqual((4f, 1f), noise.Locations[1]);
    }

    [TestMethod]
    public void SpeedMovesTheNoise()
    {
        ConstantNoise noise = new(0.5f);
        NoiseTexture texture = new(new RainbowGradient(), noise) { Scale = new Scale(1), Octaves = 1, Speed = 2 };

        texture.Sample(new Rectangle(0, 0, 0, 0));
        texture.Advance(Frame(1, 0.5));
        texture.Sample(new Rectangle(0, 0, 0, 0));

        (float x, float y) = noise.Locations[1];
        Assert.AreEqual(1, MathF.Sqrt((x * x) + (y * y)), 1E-5f);
    }

    [TestMethod]
    public void AdvanceRunsOncePerFrame()
    {
        ConstantNoise noise = new(0.5f);
        NoiseTexture texture = new(new RainbowGradient(), noise) { Octaves = 1 };

        texture.Advance(Frame(1, 0.5));
        texture.Advance(Frame(1, 0.5));
        texture.Sample(new Rectangle(0, 0, 0, 0));
        texture.Speed = 0;
        texture.Advance(Frame(2, 0.5));
        texture.Sample(new Rectangle(0, 0, 0, 0));

        (float x, float y) = noise.Locations[0];
        Assert.AreEqual(0.35f * 0.5f, MathF.Sqrt((x * x) + (y * y)), 1E-5f);
        Assert.AreEqual(noise.Locations[0], noise.Locations[1]);
    }

    [TestMethod]
    public void AdvanceAdvancesTheGradient()
    {
        RainbowGradient gradient = new();
        gradient.AddDecorator(new MoveGradientDecorator(180));
        NoiseTexture texture = new(gradient, new ValueNoise());

        texture.Advance(Frame(1, 0.5));

        Assert.AreEqual(-90, gradient.StartHue);
    }

    [TestMethod]
    public void InvalidSettingsThrow()
    {
        NoiseTexture texture = new(new RainbowGradient(), new ValueNoise());

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => texture.Octaves = 0);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => texture.Octaves = NoiseTexture.MAX_OCTAVES + 1);
        Assert.ThrowsExactly<ArgumentNullException>(() => texture.Noise = null);
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new NoiseTexture(null, new ValueNoise()));
        Assert.ThrowsExactly<ArgumentException>(() => ((ITexture)texture).Sample(new Rectangle[2], new Color[1]));
    }

    [TestMethod]
    public void DrawsAGroup()
    {
        RGBSurface surface = new();
        TestDevice device = TestDevice.CreateRow(3);
        surface.Attach(device);
        NoiseTexture texture = new(new LinearGradient(new GradientStop(0, RED), new GradientStop(1, BLUE)), new PerlinNoise());
        _ = new ListLedGroup(surface, device.Leds) { Brush = new TextureBrush(texture) };

        surface.Update(UpdateFlags.SkipCommit);

        Rectangle[] areas = CreateGrid(3, 1);
        for (int i = 0; i < 3; i++)
            Assert.AreEqual(texture.Sample(areas[i]), device.Leds[i].Color);
    }
}
