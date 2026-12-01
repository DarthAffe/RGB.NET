// ReSharper disable MemberCanBePrivate.Global

using System;
using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <inheritdoc cref="AbstractBindable" />
/// <inheritdoc cref="ITexture" />
/// <summary>
/// Represents a texture drawing a gradient.
/// </summary>
/// <remarks>
/// An area is sampled at its center.
/// </remarks>
public abstract class GradientTexture : AbstractBindable, ITexture
{
    #region Constants

    private const int CHUNK_SIZE = 64;

    #endregion

    #region Properties & Fields

    private long _lastAdvancedFrame;

    /// <summary>
    /// Gets the gradient drawn by this texture.
    /// </summary>
    public IGradient Gradient { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="GradientTexture" /> class.
    /// </summary>
    /// <param name="gradient">The gradient drawn by this texture.</param>
    protected GradientTexture(IGradient gradient)
    {
        ArgumentNullException.ThrowIfNull(gradient);

        this.Gradient = gradient;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    /// <remarks>
    /// Advances the gradient, at most once per frame.
    /// </remarks>
    public void Advance(in FrameTime time)
    {
        if (time.FrameNumber == _lastAdvancedFrame) return;
        _lastAdvancedFrame = time.FrameNumber;

        Gradient.Advance(time);
    }

    /// <inheritdoc />
    public Color Sample(in Rectangle normalizedArea)
    {
        float offset = 0;
        GetOffsets(new ReadOnlySpan<Rectangle>(in normalizedArea), new Span<float>(ref offset));
        return Gradient.GetColor(offset);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The offsets of all areas are calculated at once and the colors are taken from the gradient at once.
    /// </remarks>
    public void Sample(ReadOnlySpan<Rectangle> normalizedAreas, Span<Color> results)
    {
        if (results.Length < normalizedAreas.Length) throw new ArgumentException("The results are shorter than the areas.", nameof(results));

        IGradient gradient = Gradient;

        Span<float> offsets = stackalloc float[CHUNK_SIZE];
        for (int start = 0; start < normalizedAreas.Length; start += CHUNK_SIZE)
        {
            int count = Math.Min(CHUNK_SIZE, normalizedAreas.Length - start);
            GetOffsets(normalizedAreas.Slice(start, count), offsets[..count]);
            gradient.GetColors(offsets[..count], results.Slice(start, count));
        }
    }

    /// <summary>
    /// Gets the offsets on the gradient of the centers of the specified areas.
    /// </summary>
    /// <param name="normalizedAreas">The areas, normalized to the size of the texture.</param>
    /// <param name="offsets">The span the offsets are written to, as long as the areas.</param>
    protected abstract void GetOffsets(ReadOnlySpan<Rectangle> normalizedAreas, Span<float> offsets);

    #endregion
}
