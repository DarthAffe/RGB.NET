// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Diagnostics;
using System.Globalization;

namespace RGB.NET.Core;

/// <summary>
/// Represents a scaling.
/// </summary>
/// <remarks>
/// <c>default(Scale)</c> is [0, 0], which scales everything to nothing. Use <c>new Scale(1)</c> for no scaling.
/// </remarks>
/// <param name="Horizontal">The horizontal scaling value.</param>
/// <param name="Vertical">The vertical scaling value.</param>
[DebuggerDisplay("[Horizontal: {Horizontal}, Vertical: {Vertical}]")]
public readonly record struct Scale(float Horizontal, float Vertical)
{
    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="Scale"/> class using the provided value for horizontal and vertical scaling.
    /// </summary>
    /// <param name="scale">The value used for horizontal and vertical scaling.</param>
    public Scale(float scale)
        : this(scale, scale)
    { }

    #endregion

    #region Methods

    /// <summary>
    /// Tests whether the specified <see cref="Scale"/> is equal to this <see cref="Scale"/> within the specified tolerance.
    /// </summary>
    /// <param name="other">The scale to test.</param>
    /// <param name="tolerance">The maximum difference allowed per component.</param>
    /// <returns><c>true</c> if <paramref name="other" /> is close to this <see cref="Scale" />; otherwise, <c>false</c>.</returns>
    public bool IsCloseTo(Scale other, float tolerance = FloatExtensions.TOLERANCE)
        => (MathF.Abs(Horizontal - other.Horizontal) <= tolerance) && (MathF.Abs(Vertical - other.Vertical) <= tolerance);

    /// <summary>
    /// Converts the <see cref="Horizontal"/> and <see cref="Vertical"/> value of this <see cref="Scale"/> to a human-readable string.
    /// </summary>
    /// <returns>A string that contains the <see cref="Horizontal"/> and <see cref="Vertical"/> value of this <see cref="Scale"/>. For example "[Horizontal: 1, Vertical: 0.5]".</returns>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"[Horizontal: {Horizontal}, Vertical: {Vertical}]");

    #endregion

    #region Operators

    /// <summary>
    /// Returns a new <see cref="Scale"/> representing the addition of the <see cref="Scale"/> and the provided value.
    /// </summary>
    /// <param name="scale">The <see cref="Scale"/>.</param>
    /// <param name="value">The value to add.</param>
    /// <returns>A new <see cref="Scale"/> representing the addition of the <see cref="Scale"/> and the provided value.</returns>
    public static Scale operator +(Scale scale, float value) => new(scale.Horizontal + value, scale.Vertical + value);

    /// <summary>
    /// Returns a new <see cref="Scale"/> representing the subtraction of the <see cref="Scale"/> and the provided value.
    /// </summary>
    /// <param name="scale">The <see cref="Scale"/>.</param>
    /// <param name="value">The value to substract.</param>
    /// <returns>A new <see cref="Scale"/> representing the subtraction of the <see cref="Scale"/> and the provided value.</returns>
    public static Scale operator -(Scale scale, float value) => new(scale.Horizontal - value, scale.Vertical - value);

    /// <summary>
    /// Returns a new <see cref="Scale"/> representing the multiplication of the <see cref="Scale"/> and the provided value.
    /// </summary>
    /// <param name="scale">The <see cref="Scale"/>.</param>
    /// <param name="value">The value to multiply with.</param>
    /// <returns>A new <see cref="Scale"/> representing the multiplication of the <see cref="Scale"/> and the provided value.</returns>
    public static Scale operator *(Scale scale, float value) => new(scale.Horizontal * value, scale.Vertical * value);

    /// <summary>
    /// Returns a new <see cref="Scale"/> representing the division of the <see cref="Scale"/> and the provided value.
    /// </summary>
    /// <param name="scale">The <see cref="Scale"/>.</param>
    /// <param name="value">The value to device with.</param>
    /// <returns>A new <see cref="Scale"/> representing the division of the <see cref="Scale"/> and the provided value.</returns>
    public static Scale operator /(Scale scale, float value) => value.EqualsInTolerance(0) ? new Scale(0) : new Scale(scale.Horizontal / value, scale.Vertical / value);

    /// <summary>
    /// Converts a float to a <see cref="Scale" />.
    /// </summary>
    /// <param name="scale">The scale value to convert.</param>
    public static implicit operator Scale(float scale) => new(scale);

    #endregion
}