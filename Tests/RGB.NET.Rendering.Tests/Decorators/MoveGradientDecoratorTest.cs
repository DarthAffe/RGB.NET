using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;

namespace RGB.NET.Rendering.Tests.Decorators;

[TestClass]
public class MoveGradientDecoratorTest
{
    private static readonly Color RED = new(1f, 1, 0, 0);
    private static readonly Color BLUE = new(1f, 0, 0, 1);

    private static FrameTime Frame(long frameNumber, double deltaSeconds) => new(frameNumber, TimeSpan.FromSeconds(deltaSeconds), TimeSpan.Zero);

    [TestMethod]
    public void MovesBySpeedPerSecond()
    {
        RainbowGradient gradient = new();
        gradient.AddDecorator(new MoveGradientDecorator(180));

        gradient.Advance(Frame(1, 0.5));

        Assert.AreEqual(-90, gradient.StartHue);
        Assert.AreEqual(270, gradient.EndHue);
    }

    [TestMethod]
    public void DirectionFalseMovesBackwards()
    {
        RainbowGradient gradient = new();
        gradient.AddDecorator(new MoveGradientDecorator(180, false));

        gradient.Advance(Frame(1, 0.5));

        Assert.AreEqual(90, gradient.StartHue);
        Assert.AreEqual(450, gradient.EndHue);
    }

    [TestMethod]
    public void MovesLinearGradientToHigherOffsets()
    {
        LinearGradient gradient = new(true, new GradientStop(0, RED), new GradientStop(0.5f, BLUE));
        gradient.AddDecorator(new MoveGradientDecorator(360));

        gradient.Advance(Frame(1, 0.25));

        Assert.AreEqual(RED, gradient.GetColor(0.25f));
        Assert.AreEqual(BLUE, gradient.GetColor(0.75f));
    }

    [TestMethod]
    public void MovesEveryGradientOncePerFrame()
    {
        RainbowGradient gradient1 = new();
        RainbowGradient gradient2 = new();
        MoveGradientDecorator decorator = new(180);
        gradient1.AddDecorator(decorator);
        gradient2.AddDecorator(decorator);

        gradient1.Advance(Frame(1, 0.5));
        gradient2.Advance(Frame(1, 0.5));
        gradient1.Advance(Frame(1, 0.5));

        Assert.AreEqual(-90, gradient1.StartHue);
        Assert.AreEqual(-90, gradient2.StartHue);
    }

    [TestMethod]
    public void IsAdvancedThroughTheBrush()
    {
        RainbowGradient gradient = new();
        gradient.AddDecorator(new MoveGradientDecorator(180));
        TextureBrush brush = new(new LinearGradientTexture(new Size(10, 10), gradient));

        brush.Advance(Frame(1, 0.5));
        brush.Advance(Frame(2, 0.5));

        Assert.AreEqual(-180, gradient.StartHue);
    }

    [TestMethod]
    public void DisabledDecoratorDoesNotMove()
    {
        RainbowGradient gradient = new();
        gradient.AddDecorator(new MoveGradientDecorator(180) { IsEnabled = false });

        gradient.Advance(Frame(1, 0.5));

        Assert.AreEqual(0, gradient.StartHue);
    }
}
