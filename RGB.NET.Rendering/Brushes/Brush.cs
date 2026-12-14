// ReSharper disable VirtualMemberNeverOverridden.Global
// ReSharper disable MemberCanBePrivate.Global

using System;
using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <inheritdoc cref="Decoratable{T}" />
/// <inheritdoc cref="IBrush" />
/// <summary>
/// Represents a basic brush.
/// </summary>
public abstract class Brush : Decoratable<IBrushDecorator>, IBrush
{
    #region Properties & Fields

    private long _lastAdvancedFrame;

    /// <inheritdoc />
    public bool IsEnabled
    {
        get;
        set => SetProperty(ref field, value);
    } = true;

    /// <inheritdoc />
    public RenderMode Mode
    {
        get;
        set => SetProperty(ref field, value);
    } = RenderMode.Relative;

    /// <inheritdoc />
    public float Brightness
    {
        get;
        set => SetProperty(ref field, value);
    } = 1.0f;

    /// <inheritdoc />
    public float Opacity
    {
        get;
        set => SetProperty(ref field, value);
    } = 1.0f;

    #endregion

    #region Methods

    /// <inheritdoc />
    public void Advance(in FrameTime time)
    {
        if (time.FrameNumber == _lastAdvancedFrame) return;
        _lastAdvancedFrame = time.FrameNumber;

        AdvanceCore(time);

        foreach (IBrushDecorator decorator in Decorators)
            decorator.Advance(time);
    }

    /// <summary>
    /// Advances the animation of the brush to the specified frame.
    /// </summary>
    /// <remarks>
    /// It runs at most once per frame.
    /// </remarks>
    /// <param name="time">The timing of the frame.</param>
    protected virtual void AdvanceCore(in FrameTime time) { }

    /// <inheritdoc />
    /// <remarks>
    /// The colors are rendered by <see cref="RenderCore"/>, then modified by the enabled decorators in their order, then brightness and opacity are applied.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="results"/> is shorter than <paramref name="targets"/>.</exception>
    public void Render(in BrushContext context, ReadOnlySpan<RenderTarget> targets, Span<Color> results)
    {
        if (results.Length < targets.Length) throw new ArgumentException("The results are shorter than the targets.", nameof(results));

        results = results[..targets.Length];
        RenderCore(context, targets, results);

        foreach (IBrushDecorator decorator in Decorators)
            if (decorator.IsEnabled)
                decorator.Apply(context, targets, results);

        float brightness = Brightness;
        if (brightness < 1)
            results.Multiply(Math.Max(brightness, 0));

        float opacity = Opacity;
        if (opacity < 1)
            results.MultiplyAlpha(Math.Max(opacity, 0));
    }

    /// <summary>
    /// Renders the colors of the brush for the specified targets.
    /// </summary>
    /// <param name="context">The context to render with.</param>
    /// <param name="targets">The targets to render for.</param>
    /// <param name="results">The buffer to write the colors to, exactly one per target.</param>
    protected abstract void RenderCore(in BrushContext context, ReadOnlySpan<RenderTarget> targets, Span<Color> results);

    #endregion
}
