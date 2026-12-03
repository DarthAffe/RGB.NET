// ReSharper disable UnusedMemberInSuper.Global
// ReSharper disable UnusedMember.Global

using System;
using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <inheritdoc />
/// <summary>
/// Represents a basic brush.
/// </summary>
public interface IBrush : IDecoratable<IBrushDecorator>
{
    /// <summary>
    /// Gets or sets a bool indicating whether the brush is enabled and rendered.
    /// </summary>
    bool IsEnabled { get; set; }

    /// <summary>
    /// Gets or sets the area the brush is rendered in.
    /// </summary>
    RenderMode Mode { get; set; }

    /// <summary>
    /// Gets or sets the brightness of the brush in the range [0..1].
    /// </summary>
    float Brightness { get; set; }

    /// <summary>
    /// Gets or sets the opacity of the brush in the range [0..1].
    /// </summary>
    float Opacity { get; set; }

    /// <summary>
    /// Advances the animation of the brush and its decorators to the specified frame.
    /// It is called once per frame before <see cref="Render"/>, calls for a frame that was already advanced do nothing.
    /// </summary>
    /// <remarks>
    /// Frames are counted per surface, so an instance is meant to be drawn on one surface.
    /// Shared between surfaces it is advanced by the frames of all of them and runs too fast, or skips frames if their numbers match.
    /// </remarks>
    /// <param name="time">The timing of the frame.</param>
    void Advance(in FrameTime time);

    /// <summary>
    /// Renders the brush for the specified targets.
    /// </summary>
    /// <param name="context">The context to render with.</param>
    /// <param name="targets">The targets to render for.</param>
    /// <param name="results">The buffer to write the colors to, one per target. Needs at least as many elements as <paramref name="targets"/>.</param>
    void Render(in BrushContext context, ReadOnlySpan<RenderTarget> targets, Span<Color> results);
}
