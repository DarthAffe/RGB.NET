// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <inheritdoc />
/// <summary>
/// Represents a texture drawing a radial gradient around a center point.
/// The gradient goes from offset 0 at the center to offset 1 at the corner farthest from it.
/// </summary>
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
    /// <param name="size">The size of the texture.</param>
    /// <param name="gradient">The gradient drawn by this texture.</param>
    public RadialGradientTexture(Size size, IGradient gradient)
        : base(size, gradient)
    { }

    /// <summary>
    /// Initializes a new instance of the <see cref="RadialGradientTexture" /> class.
    /// </summary>
    /// <param name="size">The size of the texture.</param>
    /// <param name="gradient">The gradient drawn by this texture.</param>
    /// <param name="center">The center of the gradient, normalized to the size of the texture.</param>
    public RadialGradientTexture(Size size, IGradient gradient, Point center)
        : base(size, gradient)
    {
        this.Center = center;
    }

    #endregion

    #region Methods

    private static float GetReferenceDistance(Point center)
        => GradientHelper.CalculateDistance(new Point(center.X < 0.5f ? 1 : 0, center.Y < 0.5f ? 1 : 0), center);

    /// <inheritdoc />
    protected override Color GetColor(Point point) => Gradient.GetColor(GradientHelper.CalculateDistance(point, Center) / _referenceDistance);

    #endregion
}
