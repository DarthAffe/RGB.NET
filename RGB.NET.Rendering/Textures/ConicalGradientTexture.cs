// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <inheritdoc />
/// <summary>
/// Represents a texture drawing a conical gradient, going clockwise around a center point.
/// </summary>
public sealed class ConicalGradientTexture : GradientTexture
{
    #region Constants

    private const float PI2 = MathF.PI * 2.0f;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets or sets the angle (in radians) the gradient starts at. The default -π/2 starts at the top.
    /// </summary>
    public float Origin
    {
        get;
        set => SetProperty(ref field, value);
    } = MathF.Atan2(-1, 0);

    /// <summary>
    /// Gets or sets the center of the gradient, normalized to the size of the texture.
    /// </summary>
    public Point Center
    {
        get;
        set => SetProperty(ref field, value);
    } = new(0.5f, 0.5f);

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="ConicalGradientTexture" /> class around the center of the texture.
    /// </summary>
    /// <param name="size">The size of the texture.</param>
    /// <param name="gradient">The gradient drawn by this texture.</param>
    public ConicalGradientTexture(Size size, IGradient gradient)
        : base(size, gradient)
    { }

    /// <summary>
    /// Initializes a new instance of the <see cref="ConicalGradientTexture" /> class.
    /// </summary>
    /// <param name="size">The size of the texture.</param>
    /// <param name="gradient">The gradient drawn by this texture.</param>
    /// <param name="center">The center of the gradient, normalized to the size of the texture.</param>
    public ConicalGradientTexture(Size size, IGradient gradient, Point center)
        : base(size, gradient)
    {
        this.Center = center;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ConicalGradientTexture" /> class.
    /// </summary>
    /// <param name="size">The size of the texture.</param>
    /// <param name="gradient">The gradient drawn by this texture.</param>
    /// <param name="center">The center of the gradient, normalized to the size of the texture.</param>
    /// <param name="origin">The angle (in radians) the gradient starts at.</param>
    public ConicalGradientTexture(Size size, IGradient gradient, Point center, float origin)
        : base(size, gradient)
    {
        this.Center = center;
        this.Origin = origin;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override Color GetColor(Point point)
    {
        Point center = Center;
        float angle = (MathF.Atan2(point.Y - center.Y, point.X - center.X) - Origin) % PI2;
        if (angle < 0) angle += PI2;

        return Gradient.GetColor(angle / PI2);
    }

    #endregion
}
