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
    #region Properties & Fields

    private long _lastAdvancedFrame;

    /// <summary>
    /// Gets the gradient drawn by this texture.
    /// </summary>
    public IGradient Gradient { get; }

    /// <inheritdoc />
    public Size Size { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="GradientTexture" /> class.
    /// </summary>
    /// <param name="size">The size of the texture.</param>
    /// <param name="gradient">The gradient drawn by this texture.</param>
    protected GradientTexture(Size size, IGradient gradient)
    {
        ArgumentNullException.ThrowIfNull(gradient);

        this.Size = size;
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
    public Color Sample(in Rectangle normalizedArea) => GetColor(normalizedArea.Center);

    /// <summary>
    /// Gets the color at the specified location of the texture.
    /// </summary>
    /// <param name="point">The location, normalized to the size of the texture.</param>
    /// <returns>The color at the location.</returns>
    protected abstract Color GetColor(Point point);

    #endregion
}
