// ReSharper disable MemberCanBePrivate.Global

using System;
using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <inheritdoc />
/// <summary>
/// Represents a brush drawing only a single color.
/// </summary>
public sealed class SolidColorBrush : Brush
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the color drawn by this brush.
    /// </summary>
    public Color Color
    {
        get;
        set => SetProperty(ref field, value);
    }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="SolidColorBrush"/> class.
    /// </summary>
    /// <param name="color">The color drawn by this brush.</param>
    public SolidColorBrush(Color color)
    {
        this.Color = color;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void RenderCore(in BrushContext context, ReadOnlySpan<RenderTarget> targets, Span<Color> results) => results.Fill(Color);

    #endregion
}
