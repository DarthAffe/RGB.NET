using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;

namespace RGB.NET.Rendering.Tests.Decorators;

[TestClass]
public class FlashDecoratorTest
{
    private static readonly Color RED = new(1f, 1, 0, 0);

    // every phase is 0.25s and the frames are 0.125s, so all values are exact
    private static FlashDecorator CreateDecorator() => new()
    {
        Attack = 0.25f,
        Decay = 0.25f,
        Sustain = 0.25f,
        Release = 0.25f,
        Interval = 0.25f,
        AttackValue = 1,
        SustainValue = 0.5f,
        PauseValue = 0
    };

    private static FrameTime Frame(long frameNumber, double deltaSeconds) => new(frameNumber, TimeSpan.FromSeconds(deltaSeconds), TimeSpan.Zero);

    private static float RenderAlpha(TestBrush brush)
    {
        Color[] results = new Color[1];
        brush.Render(new BrushContext(new Rectangle(0, 0, 10, 10), TestTime.Frame(1)), new RenderTarget[1], results);
        return results[0].A;
    }

    [TestMethod]
    public void FollowsTheEnvelope()
    {
        TestBrush brush = new(RED);
        brush.AddDecorator(CreateDecorator());

        float[] expected = [0.5f, 1, 0.75f, 0.5f, 0.5f, 0.5f, 0.25f, 0, 0, 0, 0.5f];
        for (int i = 0; i < expected.Length; i++)
        {
            brush.Advance(Frame(i + 1, 0.125));
            Assert.AreEqual(expected[i], RenderAlpha(brush), $"Frame {i + 1}");
        }
    }

    [TestMethod]
    public void LongFramesDoNotLoseTime()
    {
        TestBrush brush = new(RED);
        brush.AddDecorator(CreateDecorator());

        brush.Advance(Frame(1, 0.875));
        Assert.AreEqual(0.25f, RenderAlpha(brush));

        // past the end of the cycle into the attack of the next one
        brush.Advance(Frame(2, 0.5));
        Assert.AreEqual(0.5f, RenderAlpha(brush));
    }

    [TestMethod]
    public void PhasesWithoutTimeAreSkipped()
    {
        TestBrush brush = new(RED);
        FlashDecorator decorator = CreateDecorator();
        decorator.Attack = 0;
        decorator.Decay = 0;
        brush.AddDecorator(decorator);

        brush.Advance(Frame(1, 0.125));
        Assert.AreEqual(0.5f, RenderAlpha(brush));
    }

    [TestMethod]
    public void OnlyTheAlphaIsChanged()
    {
        TestBrush brush = new(RED);
        brush.AddDecorator(CreateDecorator());

        brush.Advance(Frame(1, 0.375));

        Color[] results = new Color[1];
        brush.Render(new BrushContext(new Rectangle(0, 0, 10, 10), TestTime.Frame(1)), new RenderTarget[1], results);
        Assert.AreEqual(RED.WithAlpha(0.75f), results[0]);
    }

    [TestMethod]
    public void TheAlphaOfTheBrushIsKept()
    {
        TestBrush brush = new(RED.WithAlpha(0.5f));
        brush.AddDecorator(CreateDecorator());

        brush.Advance(Frame(1, 0.375));

        Assert.AreEqual(0.375f, RenderAlpha(brush));
    }

    [TestMethod]
    public void RemovesItselfAfterTheRepetitions()
    {
        TestBrush brush = new(RED);
        FlashDecorator decorator = CreateDecorator();
        decorator.Repetitions = 2;
        brush.AddDecorator(decorator);

        // a cycle is 1.25s
        brush.Advance(Frame(1, 2.375));
        Assert.HasCount(1, brush.Decorators);

        brush.Advance(Frame(2, 0.125));
        Assert.IsEmpty(brush.Decorators);
    }

    [TestMethod]
    public void InfiniteWithoutRepetitions()
    {
        TestBrush brush = new(RED);
        brush.AddDecorator(CreateDecorator());

        brush.Advance(Frame(1, 125));
        Assert.HasCount(1, brush.Decorators);
    }

    [TestMethod]
    public void AttachingRestartsTheFlash()
    {
        TestBrush brush = new(RED);
        FlashDecorator decorator = CreateDecorator();
        decorator.Repetitions = 2;
        brush.AddDecorator(decorator);

        brush.Advance(Frame(1, 2.375));
        brush.RemoveDecorator(decorator);
        brush.AddDecorator(decorator);
        Assert.AreEqual(0, RenderAlpha(brush));

        brush.Advance(Frame(2, 0.125));
        Assert.AreEqual(0.5f, RenderAlpha(brush));
        Assert.HasCount(1, brush.Decorators);
    }

    [TestMethod]
    public void DisabledDecoratorKeepsFlashingIfRequested()
    {
        TestBrush brush = new(RED);
        FlashDecorator decorator = new(advanceIfDisabled: true) { Attack = 0.25f, IsEnabled = false };
        brush.AddDecorator(decorator);

        brush.Advance(Frame(1, 0.125));
        Assert.AreEqual(1, RenderAlpha(brush));

        decorator.IsEnabled = true;
        Assert.AreEqual(0.5f, RenderAlpha(brush));
    }
}
