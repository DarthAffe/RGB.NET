// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <inheritdoc />
/// <summary>
/// Represents a texture drawing a radial gradient around a center point.
/// </summary>
/// <remarks>
/// The gradient goes from offset 0 at the center to offset 1 at the corner farthest from it.
/// </remarks>
public sealed class RadialGradientTexture : GradientTexture
{
    #region Properties & Fields

    private float _referenceDistance = GetReferenceDistance(new Point(0.5f, 0.5f));

    /// <summary>
    /// Gets or sets the center of the gradient, normalized to the size of the texture.
    /// </summary>
    public Point Center
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
                _referenceDistance = GetReferenceDistance(value);
        }
    } = new(0.5f, 0.5f);

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="RadialGradientTexture" /> class around the center of the texture.
    /// </summary>
    /// <param name="gradient">The gradient drawn by this texture.</param>
    public RadialGradientTexture(IGradient gradient)
        : base(gradient)
    { }

    /// <summary>
    /// Initializes a new instance of the <see cref="RadialGradientTexture" /> class.
    /// </summary>
    /// <param name="gradient">The gradient drawn by this texture.</param>
    /// <param name="center">The center of the gradient, normalized to the size of the texture.</param>
    public RadialGradientTexture(IGradient gradient, Point center)
        : base(gradient)
    {
        this.Center = center;
    }

    #endregion

    #region Methods

    private static float GetReferenceDistance(Point center)
        => GradientHelper.CalculateDistance(new Point(center.X < 0.5f ? 1 : 0, center.Y < 0.5f ? 1 : 0), center);

    /// <inheritdoc />
    protected override void GetOffsets(ReadOnlySpan<Rectangle> normalizedAreas, Span<float> offsets)
    {
        Point center = Center;
        float referenceDistance = _referenceDistance;

        for (int i = 0; i < normalizedAreas.Length; i++)
            offsets[i] = GradientHelper.CalculateDistance(normalizedAreas[i].Center, center) / referenceDistance;
    }

    #endregion
}
