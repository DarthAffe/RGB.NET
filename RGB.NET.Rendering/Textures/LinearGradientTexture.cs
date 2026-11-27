// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <inheritdoc />
/// <summary>
/// Represents a texture drawing a linear gradient.
/// </summary>
public sealed class LinearGradientTexture : GradientTexture
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the start of the gradient, normalized to the size of the texture.
    /// </summary>
    public Point StartPoint
    {
        get;
        set => SetProperty(ref field, value);
    } = new(0, 0.5f);

    /// <summary>
    /// Gets or sets the end of the gradient, normalized to the size of the texture.
    /// </summary>
    public Point EndPoint
    {
        get;
        set => SetProperty(ref field, value);
    } = new(1, 0.5f);

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="LinearGradientTexture" /> class drawing from left to right.
    /// </summary>
    /// <param name="size">The size of the texture.</param>
    /// <param name="gradient">The gradient drawn by this texture.</param>
    public LinearGradientTexture(Size size, IGradient gradient)
        : base(size, gradient)
    { }

    /// <summary>
    /// Initializes a new instance of the <see cref="LinearGradientTexture" /> class.
    /// </summary>
    /// <param name="size">The size of the texture.</param>
    /// <param name="gradient">The gradient drawn by this texture.</param>
    /// <param name="startPoint">The start of the gradient, normalized to the size of the texture.</param>
    /// <param name="endPoint">The end of the gradient, normalized to the size of the texture.</param>
    public LinearGradientTexture(Size size, IGradient gradient, Point startPoint, Point endPoint)
        : base(size, gradient)
    {
        this.StartPoint = startPoint;
        this.EndPoint = endPoint;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override Color GetColor(Point point) => Gradient.GetColor(GradientHelper.CalculateLinearGradientOffset(StartPoint, EndPoint, point));

    #endregion
}
