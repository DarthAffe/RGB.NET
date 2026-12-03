using System;
using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <inheritdoc />
/// <summary>
/// Represents a <see cref="IDecorator"/> decorating a <see cref="IBrush"/>.
/// </summary>
public interface IBrushDecorator : IDecorator
{
    /// <summary>
    /// Modifies the colors rendered by the brush.
    /// </summary>
    /// <param name="context">The context the brush is rendered with.</param>
    /// <param name="targets">The targets the brush is rendered for.</param>
    /// <param name="colors">The colors rendered by the brush, one per target.</param>
    void Apply(in BrushContext context, ReadOnlySpan<RenderTarget> targets, Span<Color> colors);
}
