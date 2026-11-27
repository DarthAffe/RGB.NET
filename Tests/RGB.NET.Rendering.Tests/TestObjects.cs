using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;

namespace RGB.NET.Rendering.Tests;

internal static class ColorAssert
{
    public static void AreClose(Color expected, Color actual, float tolerance = 1E-6f)
        => Assert.IsTrue(expected.IsCloseTo(actual, tolerance),
                         $"Expected [A: {expected.A}, R: {expected.R}, G: {expected.G}, B: {expected.B}] but was [A: {actual.A}, R: {actual.R}, G: {actual.G}, B: {actual.B}]");
}

internal static class TestTime
{
    public static FrameTime Frame(long frameNumber) => new(frameNumber, TimeSpan.FromMilliseconds(16), TimeSpan.FromMilliseconds(16 * (frameNumber - 1)));
}

/// <summary>
/// A brush filling every target with its color and counting how often it advanced.
/// </summary>
internal sealed class TestBrush(Color color) : Brush
{
    public int AdvanceCount { get; private set; }

    protected override void AdvanceCore(in FrameTime time) => AdvanceCount++;

    protected override void RenderCore(in BrushContext context, ReadOnlySpan<RenderTarget> targets, Span<Color> results) => results.Fill(color);
}

/// <summary>
/// A decorator logging its calls and running an optional action when applied.
/// </summary>
internal sealed class TestDecorator(string name, List<string> log = null) : Decorator, IBrushDecorator
{
    public int AdvanceCount { get; private set; }
    public List<IDecoratable> Attached { get; } = [];
    public List<IDecoratable> Detached { get; } = [];
    public Action<TestDecorator, Span<Color>> OnApply { get; init; }

    public new bool AdvanceIfDisabled
    {
        get => base.AdvanceIfDisabled;
        set => base.AdvanceIfDisabled = value;
    }

    public new ImmutableArray<IDecoratable> DecoratedObjects => base.DecoratedObjects;

    public void Apply(in BrushContext context, ReadOnlySpan<RenderTarget> targets, Span<Color> colors)
    {
        log?.Add(name);
        OnApply?.Invoke(this, colors);
    }

    public new void Detach() => base.Detach();

    protected override void AdvanceCore(in FrameTime time) => AdvanceCount++;

    public override void OnAttached(IDecoratable decoratable)
    {
        base.OnAttached(decoratable);
        Attached.Add(decoratable);
    }

    public override void OnDetached(IDecoratable decoratable)
    {
        base.OnDetached(decoratable);
        Detached.Add(decoratable);
    }
}

/// <summary>
/// A decorator of another kind than <see cref="IBrushDecorator"/>.
/// </summary>
internal sealed class OtherDecorator : Decorator;
