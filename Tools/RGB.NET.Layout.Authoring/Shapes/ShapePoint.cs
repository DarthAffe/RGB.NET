// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;

namespace RGB.NET.Layout.Authoring.Shapes;

/// <summary>
/// Represents a point of a <see cref="ShapeOutline"/>, in 0 to 1 of a box or in mm.
/// </summary>
/// <param name="X">The horizontal position.</param>
/// <param name="Y">The vertical position.</param>
public readonly record struct ShapePoint(double X, double Y)
{
    #region Methods

    /// <summary>
    /// Gets the distance to another point.
    /// </summary>
    /// <param name="other">The other point.</param>
    /// <returns>The distance.</returns>
    public double DistanceTo(ShapePoint other) => Math.Sqrt(((X - other.X) * (X - other.X)) + ((Y - other.Y) * (Y - other.Y)));

    /// <summary>
    /// Gets the point at a position between two points.
    /// </summary>
    /// <param name="from">The point at 0.</param>
    /// <param name="to">The point at 1.</param>
    /// <param name="t">The position, 0 to 1.</param>
    /// <returns>The point.</returns>
    public static ShapePoint Lerp(ShapePoint from, ShapePoint to, double t) => new(from.X + ((to.X - from.X) * t), from.Y + ((to.Y - from.Y) * t));

    /// <summary>
    /// Adds two points like vectors.
    /// </summary>
    /// <param name="left">The first point.</param>
    /// <param name="right">The second point.</param>
    /// <returns>The sum.</returns>
    public static ShapePoint Add(ShapePoint left, ShapePoint right) => new(left.X + right.X, left.Y + right.Y);

    /// <summary>
    /// Subtracts a point from another like vectors.
    /// </summary>
    /// <param name="left">The point to subtract from.</param>
    /// <param name="right">The point to subtract.</param>
    /// <returns>The difference.</returns>
    public static ShapePoint Subtract(ShapePoint left, ShapePoint right) => new(left.X - right.X, left.Y - right.Y);

    /// <summary>
    /// Multiplies a point like a vector.
    /// </summary>
    /// <param name="point">The point.</param>
    /// <param name="factor">The factor.</param>
    /// <returns>The product.</returns>
    public static ShapePoint Multiply(ShapePoint point, double factor) => new(point.X * factor, point.Y * factor);

    /// <inheritdoc cref="Add"/>
    public static ShapePoint operator +(ShapePoint left, ShapePoint right) => Add(left, right);

    /// <inheritdoc cref="Subtract"/>
    public static ShapePoint operator -(ShapePoint left, ShapePoint right) => Subtract(left, right);

    /// <inheritdoc cref="Multiply"/>
    public static ShapePoint operator *(ShapePoint point, double factor) => Multiply(point, factor);

    /// <inheritdoc cref="Multiply"/>
    public static ShapePoint operator *(double factor, ShapePoint point) => Multiply(point, factor);

    #endregion
}
