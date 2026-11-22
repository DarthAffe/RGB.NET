// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Diagnostics;

namespace RGB.NET.Core;

/// <summary>
/// Represents a point consisting of a X- and a Y-position.
/// </summary>
/// <param name="X">The X-position of this <see cref="Point"/>.</param>
/// <param name="Y">The Y-position of this <see cref="Point"/>.</param>
[DebuggerDisplay("[X: {X}, Y: {Y}]")]
public readonly record struct Point(float X, float Y)
{
    #region Constants

    private static readonly Point INVALID = new(float.NaN, float.NaN);
    /// <summary>
    /// Gets a [NaN,NaN]-Point.
    /// </summary>
    public static ref readonly Point Invalid => ref INVALID;

    #endregion

    #region Methods

    /// <summary>
    /// Tests whether the specified <see cref="Point"/> is equal to this <see cref="Point"/> within the specified tolerance.
    /// </summary>
    /// <param name="other">The point to test.</param>
    /// <param name="tolerance">The maximum difference allowed per component.</param>
    /// <returns><c>true</c> if <paramref name="other" /> is close to this <see cref="Point" />; otherwise, <c>false</c>.</returns>
    public bool IsCloseTo(Point other, float tolerance = FloatExtensions.TOLERANCE)
        => (MathF.Abs(X - other.X) <= tolerance) && (MathF.Abs(Y - other.Y) <= tolerance);

    /// <summary>
    /// Converts the <see cref="X"/>- and <see cref="Y"/>-position of this <see cref="Point"/> to a human-readable string.
    /// </summary>
    /// <returns>A string that contains the <see cref="X"/> and <see cref="Y"/>  of this <see cref="Point"/>. For example "[X: 100, Y: 20]".</returns>
    public override string ToString() => $"[X: {X}, Y: {Y}]";

    #endregion

    #region Operators

    /// <summary>
    /// Returns a new <see cref="Point"/> representing the addition of the two provided <see cref="Point"/>.
    /// </summary>
    /// <param name="point1">The first <see cref="Point"/>.</param>
    /// <param name="point2">The second <see cref="Point"/>.</param>
    /// <returns>A new <see cref="Point"/> representing the addition of the two provided <see cref="Point"/>.</returns>
    public static Point operator +(Point point1, Point point2) => new(point1.X + point2.X, point1.Y + point2.Y);

    /// <summary>
    /// Returns a new <see cref="Rectangle"/> created from the provided <see cref="Point"/> and <see cref="Size"/>.
    /// </summary>
    /// <param name="point">The <see cref="Point"/> of the rectangle.</param>
    /// <param name="size">The <see cref="Size"/> of the rectangle.</param>
    /// <returns>The rectangle created from the provided <see cref="Point"/> and <see cref="Size"/>.</returns>
    public static Rectangle operator +(Point point, Size size) => new(point, size);

    /// <summary>
    /// Returns a new <see cref="Point"/> representing the subtraction of the two provided <see cref="Point"/>.
    /// </summary>
    /// <param name="point1">The first <see cref="Point"/>.</param>
    /// <param name="point2">The second <see cref="Point"/>.</param>
    /// <returns>A new <see cref="Point"/> representing the subtraction of the two provided <see cref="Point"/>.</returns>
    public static Point operator -(Point point1, Point point2) => new(point1.X - point2.X, point1.Y - point2.Y);

    /// <summary>
    /// Returns a new <see cref="Point"/> representing the multiplication of the two provided <see cref="Point"/>.
    /// </summary>
    /// <param name="point1">The first <see cref="Point"/>.</param>
    /// <param name="point2">The second <see cref="Point"/>.</param>
    /// <returns>A new <see cref="Point"/> representing the multiplication of the two provided <see cref="Point"/>.</returns>
    public static Point operator *(Point point1, Point point2) => new(point1.X * point2.X, point1.Y * point2.Y);

    /// <summary>
    /// Returns a new <see cref="Point"/> representing the division of the two provided <see cref="Point"/>.
    /// </summary>
    /// <param name="point1">The first <see cref="Point"/>.</param>
    /// <param name="point2">The second <see cref="Point"/>.</param>
    /// <returns>A new <see cref="Point"/> representing the division of the two provided <see cref="Point"/>.</returns>
    public static Point operator /(Point point1, Point point2)
    {
        if (point2.X.EqualsInTolerance(0) || point2.Y.EqualsInTolerance(0)) return Invalid;
        return new Point(point1.X / point2.X, point1.Y / point2.Y);
    }

    /// <summary>
    /// Returns a new <see cref="Point"/> representing the multiplication of the <see cref="Point"/> and the provided <see cref="Scale"/>.
    /// </summary>
    /// <param name="point">The <see cref="Point"/>.</param>
    /// <param name="scale">The <see cref="Scale"/>.</param>
    /// <returns>A new <see cref="Point"/> representing the multiplication of the <see cref="Point"/> and the provided <see cref="Scale"/>.</returns>
    public static Point operator *(Point point, Scale scale) => new(point.X * scale.Horizontal, point.Y * scale.Vertical);

    #endregion
}