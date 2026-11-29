// ReSharper disable MemberCanBePrivate.Global

using System;
using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <inheritdoc />
/// <summary>
/// Represents a brush drawing a texture stretched over its area.
/// </summary>
public sealed class TextureBrush : Brush
{
    #region Constants

    // the targets are sampled in chunks, so the areas fit on the stack
    private const int CHUNK_SIZE = 64;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets or sets the texture drawn by this brush.
    /// </summary>
    public ITexture Texture
    {
        get;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            SetProperty(ref field, value);
        }
    }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="TextureBrush" /> class.
    /// </summary>
    /// <param name="texture">The texture drawn by this brush.</param>
    public TextureBrush(ITexture texture)
    {
        this.Texture = texture;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void AdvanceCore(in FrameTime time) => Texture.Advance(time);

    /// <inheritdoc />
    protected override void RenderCore(in BrushContext context, ReadOnlySpan<RenderTarget> targets, Span<Color> results)
    {
        ITexture texture = Texture;

        ReadOnlySpan<Rectangle> normalizedRectangles = context.NormalizedRectangles;
        if (normalizedRectangles.Length == targets.Length)
        {
            texture.Sample(normalizedRectangles, results);
            return;
        }

        Rectangle area = context.Area;

        Span<Rectangle> normalizedAreas = stackalloc Rectangle[CHUNK_SIZE];
        for (int start = 0; start < targets.Length; start += CHUNK_SIZE)
        {
            int count = Math.Min(CHUNK_SIZE, targets.Length - start);
            for (int i = 0; i < count; i++)
                normalizedAreas[i] = targets[start + i].Rectangle.NormalizeTo(area);

            texture.Sample(normalizedAreas[..count], results.Slice(start, count));
        }
    }

    #endregion
}
