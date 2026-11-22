// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Diagnostics;

namespace RGB.NET.Core;

/// <summary>
/// Represents a size consisting of a width and a height.
/// </summary>
/// <param name="Width">The width component value of this <see cref="Size"/>.</param>
/// <param name="Height">The height component value of this <see cref="Size"/>.</param>
[DebuggerDisplay("[Width: {Width}, Height: {Height}]")]
public readonly record struct Size(float Width, float Height)
{
    #region Constants

    private static readonly Size INVALID = new(float.NaN, float.NaN);
    /// <summary>
    /// Gets a [NaN,NaN]-Size.
    /// </summary>
    public static ref readonly Size Invalid => ref INVALID;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="Size" /> using the provided size to define a square.
    /// </summary>
    /// <param name="size">The size used for the <see cref="Width" /> component value and the <see cref="Height" /> component value.</param>
    public Size(float size)
        : this(size, size)
    { }

    #endregion

    #region Methods

    /// <summary>
    /// Tests whether the specified <see cref="Size"/> is equal to this <see cref="Size"/> within the specified tolerance.
    /// </summary>
    /// <param name="other">The size to test.</param>
    /// <param name="tolerance">The maximum difference allowed per component.</param>
    /// <returns><c>true</c> if <paramref name="other" /> is close to this <see cref="Size" />; otherwise, <c>false</c>.</returns>
    public bool IsCloseTo(Size other, float tolerance = FloatExtensions.TOLERANCE)
        => (MathF.Abs(Width - other.Width) <= tolerance) && (MathF.Abs(Height - other.Height) <= tolerance);

    /// <summary>
    /// Converts the <see cref="Width"/> and <see cref="Height"/> of this <see cref="Size"/> to a human-readable string.
    /// </summary>
    /// <returns>A string that contains the <see cref="Width"/> and <see cref="Height"/>  of this <see cref="Size"/>. For example "[Width: 100, Height: 20]".</returns>
    public override string ToString() => $"[Width: {Width}, Height: {Height}]";

    #endregion

    #region Operators

    /// <summary>
    /// Returns a new <see cref="Size"/> representing the addition of the two provided <see cref="Size"/>.
    /// </summary>
    /// <param name="size1">The first <see cref="Size"/>.</param>
    /// <param name="size2">The second <see cref="Size"/>.</param>
    /// <returns>A new <see cref="Size"/> representing the addition of the two provided <see cref="Size"/>.</returns>
    public static Size operator +(Size size1, Size size2) => new(size1.Width + size2.Width, size1.Height + size2.Height);

    /// <summary>
    /// Returns a new <see cref="Rectangle"/> created from the provided <see cref="Point"/> and <see cref="Size"/>.
    /// </summary>
    /// <param name="size">The <see cref="Size"/> of the rectangle.</param>
    /// <param name="point">The <see cref="Point"/> of the rectangle.</param>
    /// <returns>The rectangle created from the provided <see cref="Point"/> and <see cref="Size"/>.</returns>
    public static Rectangle operator +(Size size, Point point) => new(point, size);

    /// <summary>
    /// Returns a new <see cref="Size"/> representing the subtraction of the two provided <see cref="Size"/>.
    /// </summary>
    /// <param name="size1">The first <see cref="Size"/>.</param>
    /// <param name="size2">The second <see cref="Size"/>.</param>
    /// <returns>A new <see cref="Size"/> representing the subtraction of the two provided <see cref="Size"/>.</returns>
    public static Size operator -(Size size1, Size size2) => new(size1.Width - size2.Width, size1.Height - size2.Height);

    /// <summary>
    /// Returns a new <see cref="Size"/> representing the multiplication of the two provided <see cref="Size"/>.
    /// </summary>
    /// <param name="size1">The first <see cref="Size"/>.</param>
    /// <param name="size2">The second <see cref="Size"/>.</param>
    /// <returns>A new <see cref="Size"/> representing the multiplication of the two provided <see cref="Size"/>.</returns>
    public static Size operator *(Size size1, Size size2) => new(size1.Width * size2.Width, size1.Height * size2.Height);

    /// <summary>
    /// Returns a new <see cref="Size"/> representing the multiplication of the <see cref="Size"/> and the provided factor.
    /// </summary>
    /// <param name="size">The <see cref="Size"/>.</param>
    /// <param name="factor">The factor by which the <see cref="Size"/> should be multiplied.</param>
    /// <returns>A new <see cref="Size"/> representing the multiplication of the <see cref="Size"/> and the provided factor.</returns>
    public static Size operator *(Size size, float factor) => new(size.Width * factor, size.Height * factor);

    /// <summary>
    /// Returns a new <see cref="Size"/> representing the division of the two provided <see cref="Size"/>.
    /// </summary>
    /// <param name="size1">The first <see cref="Size"/>.</param>
    /// <param name="size2">The second <see cref="Size"/>.</param>
    /// <returns>A new <see cref="Size"/> representing the division of the two provided <see cref="Size"/>.</returns>
    public static Size operator /(Size size1, Size size2)
        => size2.Width.EqualsInTolerance(0) || size2.Height.EqualsInTolerance(0)
               ? Invalid : new Size(size1.Width / size2.Width, size1.Height / size2.Height);

    /// <summary>
    /// Returns a new <see cref="Size"/> representing the division of the <see cref="Size"/> and the provided factor.
    /// </summary>
    /// <param name="size">The <see cref="Size"/>.</param>
    /// <param name="factor">The factor by which the <see cref="Size"/> should be divided.</param>
    /// <returns>A new <see cref="Size"/> representing the division of the <see cref="Size"/> and the provided factor.</returns>
    public static Size operator /(Size size, float factor) => factor.EqualsInTolerance(0) ? Invalid : new Size(size.Width / factor, size.Height / factor);

    /// <summary>
    /// Returns a new <see cref="Size"/> representing the multiplication of the <see cref="Size"/> and the specified <see cref="Scale"/>.
    /// </summary>
    /// <param name="size">The <see cref="Size"/> to scale.</param>
    /// <param name="scale">The scaling factor.</param>
    /// <returns>A new <see cref="Size"/> representing the multiplication of the <see cref="Size"/> and the specified <see cref="Scale"/>.</returns>
    public static Size operator *(Size size, Scale scale) => new(size.Width * scale.Horizontal, size.Height * scale.Vertical);

    #endregion
}