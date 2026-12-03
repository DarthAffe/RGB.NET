// ReSharper disable VirtualMemberNeverOverridden.Global

using System;
using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <inheritdoc cref="Decoratable{T}" />
/// <inheritdoc cref="IGradient" />
/// <summary>
/// Represents a basic gradient.
/// </summary>
public abstract class Gradient : Decoratable<IGradientDecorator>, IGradient
{
    #region Properties & Fields

    private long _lastAdvancedFrame;

    #endregion

    #region Events

    /// <inheritdoc />
    public event EventHandler? GradientChanged;

    #endregion

    #region Methods

    /// <inheritdoc />
    public abstract Color GetColor(float offset);

    /// <inheritdoc />
    public virtual void GetColors(ReadOnlySpan<float> offsets, Span<Color> results)
    {
        if (results.Length < offsets.Length) throw new ArgumentException("The results are shorter than the offsets.", nameof(results));

        for (int i = 0; i < offsets.Length; i++)
            results[i] = GetColor(offsets[i]);
    }

    /// <inheritdoc />
    public abstract void Move(float offset);

    /// <inheritdoc />
    public void Advance(in FrameTime time)
    {
        if (time.FrameNumber == _lastAdvancedFrame) return;
        _lastAdvancedFrame = time.FrameNumber;

        AdvanceCore(time);

        foreach (IGradientDecorator decorator in Decorators)
            decorator.Advance(time);
    }

    /// <summary>
    /// Advances the animation of the gradient to the specified frame.
    /// </summary>
    /// <remarks>
    /// It runs at most once per frame.
    /// </remarks>
    /// <param name="time">The timing of the frame.</param>
    protected virtual void AdvanceCore(in FrameTime time) { }

    /// <summary>
    /// Raises <see cref="GradientChanged"/>.
    /// </summary>
    protected void OnGradientChanged() => GradientChanged?.Invoke(this, EventArgs.Empty);

    #endregion
}
