// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;

namespace RGB.NET.Layout.Authoring.Shapes;

/// <summary>
/// Represents the area a <see cref="ShapeOutline"/> covers.
/// </summary>
/// <param name="X">The left.</param>
/// <param name="Y">The top.</param>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
public readonly record struct ShapeBounds(double X, double Y, double Width, double Height)
{
    #region Properties & Fields

    /// <summary>
    /// Gets the right.
    /// </summary>
    public double Right => X + Width;

    /// <summary>
    /// Gets the bottom.
    /// </summary>
    public double Bottom => Y + Height;

    #endregion

    #region Methods

    /// <summary>
    /// Gets the area that covers this one and a point.
    /// </summary>
    /// <param name="point">The point.</param>
    /// <returns>The area.</returns>
    public ShapeBounds Include(ShapePoint point)
    {
        double left = Math.Min(X, point.X);
        double top = Math.Min(Y, point.Y);
        return new ShapeBounds(left, top, Math.Max(Right, point.X) - left, Math.Max(Bottom, point.Y) - top);
    }

    /// <summary>
    /// Gets the area that covers this one and another.
    /// </summary>
    /// <param name="other">The other area.</param>
    /// <returns>The area.</returns>
    public ShapeBounds Include(ShapeBounds other) => Include(new ShapePoint(other.X, other.Y)).Include(new ShapePoint(other.Right, other.Bottom));

    #endregion
}
