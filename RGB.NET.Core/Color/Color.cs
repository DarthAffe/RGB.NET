// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global
// ReSharper disable UnusedMethodReturnValue.Global

using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace RGB.NET.Core;

/// <summary>
/// Represents an ARGB (alpha, red, green, blue) color.
/// All components are stored as percentages in the range [0..1].
/// </summary>
[DebuggerDisplay("[A: {A}, R: {R}, G: {G}, B: {B}]")]
[StructLayout(LayoutKind.Sequential)]
public readonly struct Color : IEquatable<Color>
{
    #region Constants

    // half a step of an 8-bit channel
    private const float DEFAULT_TOLERANCE = 1.0f / 512.0f;

    private static readonly Color TRANSPARENT = new(0, 0, 0, 0);

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets a transparent color [A: 0, R: 0, G: 0, B: 0].
    /// </summary>
    public static Color Transparent => TRANSPARENT;

    /// <summary>
    /// Gets the alpha component value of this <see cref="Color"/> as percentage in the range [0..1].
    /// </summary>
    public readonly float A;

    /// <summary>
    /// Gets the red component value of this <see cref="Color"/> as percentage in the range [0..1].
    /// </summary>
    public readonly float R;

    /// <summary>
    /// Gets the green component value of this <see cref="Color"/> as percentage in the range [0..1].
    /// </summary>
    public readonly float G;

    /// <summary>
    /// Gets the blue component value of this <see cref="Color"/> as percentage in the range [0..1].
    /// </summary>
    public readonly float B;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="Color"/> struct using ARGB-percent values.
    /// Values outside of [0..1] are clamped.
    /// </summary>
    /// <remarks>
    /// Use <see cref="FromRgb"/> or <see cref="FromArgb"/> for byte values. Integers passed here are taken as percentages and clamped to 1.
    /// </remarks>
    /// <param name="a">The alpha component value of this <see cref="Color"/>.</param>
    /// <param name="r">The red component value of this <see cref="Color"/>.</param>
    /// <param name="g">The green component value of this <see cref="Color"/>.</param>
    /// <param name="b">The blue component value of this <see cref="Color"/>.</param>
    public Color(float a, float r, float g, float b)
    {
        this.A = a.Clamp(0, 1);
        this.R = r.Clamp(0, 1);
        this.G = g.Clamp(0, 1);
        this.B = b.Clamp(0, 1);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Creates a new opaque <see cref="Color"/> from RGB byte values.
    /// </summary>
    /// <param name="r">The red component value.</param>
    /// <param name="g">The green component value.</param>
    /// <param name="b">The blue component value.</param>
    /// <returns>The color created from the values.</returns>
    public static Color FromRgb(byte r, byte g, byte b) => FromArgb(byte.MaxValue, r, g, b);

    /// <summary>
    /// Creates a new <see cref="Color"/> from ARGB byte values.
    /// </summary>
    /// <param name="a">The alpha component value.</param>
    /// <param name="r">The red component value.</param>
    /// <param name="g">The green component value.</param>
    /// <param name="b">The blue component value.</param>
    /// <returns>The color created from the values.</returns>
    public static Color FromArgb(byte a, byte r, byte g, byte b)
        => new(a.GetPercentageFromByteValue(), r.GetPercentageFromByteValue(), g.GetPercentageFromByteValue(), b.GetPercentageFromByteValue());

    /// <summary>
    /// Creates a new <see cref="Color"/> from RGB-percent values in the range [0..1].
    /// </summary>
    /// <param name="r">The red component value.</param>
    /// <param name="g">The green component value.</param>
    /// <param name="b">The blue component value.</param>
    /// <param name="a">The alpha component value.</param>
    /// <returns>The color created from the values.</returns>
    public static Color FromScRgb(float r, float g, float b, float a = 1.0f) => new(a, r, g, b);

    /// <summary>
    /// Creates a new <see cref="Color"/> from HSV values.
    /// </summary>
    /// <param name="hue">The hue in degrees.</param>
    /// <param name="saturation">The saturation in the range [0..1].</param>
    /// <param name="value">The value in the range [0..1].</param>
    /// <param name="a">The alpha component value in the range [0..1].</param>
    /// <returns>The color created from the values.</returns>
    public static Color FromHsv(float hue, float saturation, float value, float a = 1.0f) => HSVColor.Create(a, hue, saturation, value);

    /// <summary>
    /// Blends the foreground over the background (source-over).
    /// </summary>
    /// <param name="background">The color to blend over.</param>
    /// <param name="foreground">The color to blend.</param>
    /// <returns>The blended color.</returns>
    public static Color Blend(in Color background, in Color foreground)
    {
        float alpha = foreground.A;
        if (alpha <= 0) return background;
        if (alpha >= 1) return foreground;

        float backgroundWeight = background.A * (1.0f - alpha);
        float resultAlpha = alpha + backgroundWeight;

        Vector128<float> blended = ((foreground.AsVector128() * alpha) + (background.AsVector128() * backgroundWeight)) * (1.0f / resultAlpha);
        return FromVector128Clamped(blended.WithElement(0, resultAlpha));
    }

    /// <summary>
    /// Linearly interpolates between two colors.
    /// </summary>
    /// <param name="from">The color at <paramref name="t"/> = 0.</param>
    /// <param name="to">The color at <paramref name="t"/> = 1.</param>
    /// <param name="t">The interpolation factor. It's clamped to [0..1].</param>
    /// <returns>The interpolated color.</returns>
    public static Color Lerp(in Color from, in Color to, float t)
    {
        t = t.Clamp(0, 1);
        return FromVector128Clamped((from.AsVector128() * (1.0f - t)) + (to.AsVector128() * t));
    }

    /// <summary>
    /// Creates a copy of this <see cref="Color"/> with the specified alpha value.
    /// </summary>
    /// <param name="a">The new alpha component value in the range [0..1].</param>
    /// <returns>The new color.</returns>
    public Color WithAlpha(float a) => new(a, R, G, B);

    /// <summary>
    /// Tests whether the specified <see cref="Color"/> is equal to this <see cref="Color"/> within the specified tolerance.
    /// </summary>
    /// <param name="other">The color to test.</param>
    /// <param name="tolerance">The maximum difference allowed per component. Defaults to half a step of an 8-bit channel.</param>
    /// <returns><c>true</c> if <paramref name="other" /> is close to this <see cref="Color" />; otherwise, <c>false</c>.</returns>
    public bool IsCloseTo(in Color other, float tolerance = DEFAULT_TOLERANCE)
        => Vector128.LessThanOrEqualAll(Vector128.Abs(AsVector128() - other.AsVector128()), Vector128.Create(tolerance));

    /// <summary>
    /// Gets the components of this <see cref="Color"/> as vector in the order A, R, G, B.
    /// </summary>
    /// <returns>The vector containing the components.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector128<float> AsVector128() => Unsafe.BitCast<Color, Vector128<float>>(this);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Color FromVector128Clamped(Vector128<float> vector)
        => Unsafe.BitCast<Vector128<float>, Color>(Vector128.Min(Vector128.Max(vector, Vector128<float>.Zero), Vector128<float>.One));

    /// <summary>
    /// Converts the individual byte values of this <see cref="Color"/> to a human-readable string.
    /// </summary>
    /// <returns>A string that contains the individual byte values of this <see cref="Color"/>. For example "[A: 255, R: 255, G: 0, B: 0]".</returns>
    public override string ToString() => $"[A: {this.GetA()}, R: {this.GetR()}, G: {this.GetG()}, B: {this.GetB()}]";

    /// <summary>
    /// Tests whether the specified <see cref="Color" /> is equal to this <see cref="Color" />.
    /// </summary>
    /// <param name="other">The color to test.</param>
    /// <returns><c>true</c> if <paramref name="other" /> is equal to this <see cref="Color" />; otherwise, <c>false</c>.</returns>
    public bool Equals(Color other) => A.Equals(other.A) && R.Equals(other.R) && G.Equals(other.G) && B.Equals(other.B);

    /// <summary>
    /// Tests whether the specified object is a <see cref="Color" /> and is equal to this <see cref="Color" />.
    /// </summary>
    /// <param name="obj">The object to test.</param>
    /// <returns><c>true</c> if <paramref name="obj" /> is a <see cref="Color" /> equal to this <see cref="Color" />; otherwise, <c>false</c>.</returns>
    public override bool Equals(object? obj) => obj is Color other && Equals(other);

    /// <summary>
    /// Returns a hash code for this <see cref="Color" />.
    /// </summary>
    /// <returns>An integer value that specifies the hash code for this <see cref="Color" />.</returns>
    public override int GetHashCode() => HashCode.Combine(A, R, G, B);

    #endregion

    #region Operators

    /// <summary>
    /// Returns a value that indicates whether two specified <see cref="Color" /> are equal.
    /// </summary>
    /// <param name="color1">The first <see cref="Color" /> to compare.</param>
    /// <param name="color2">The second <see cref="Color" /> to compare.</param>
    /// <returns><c>true</c> if <paramref name="color1" /> and <paramref name="color2" /> are equal; otherwise, <c>false</c>.</returns>
    public static bool operator ==(Color color1, Color color2) => color1.Equals(color2);

    /// <summary>
    /// Returns a value that indicates whether two specified <see cref="Color" /> are equal.
    /// </summary>
    /// <param name="color1">The first <see cref="Color" /> to compare.</param>
    /// <param name="color2">The second <see cref="Color" /> to compare.</param>
    /// <returns><c>true</c> if <paramref name="color1" /> and <paramref name="color2" /> are not equal; otherwise, <c>false</c>.</returns>
    public static bool operator !=(Color color1, Color color2) => !(color1 == color2);

    #endregion
}