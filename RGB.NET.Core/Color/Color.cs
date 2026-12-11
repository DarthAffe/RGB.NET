// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global
// ReSharper disable UnusedMethodReturnValue.Global

using System;
using System.Buffers;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using HPPH;

namespace RGB.NET.Core;

/// <summary>
/// Represents an ARGB (alpha, red, green, blue) color.
/// </summary>
/// <remarks>
/// All components are stored as percentages in the range [0..1].
/// In JSON it is written as "#AARRGGBB" if that is exact, see <see cref="ColorJsonConverter"/>.
/// </remarks>
[DebuggerDisplay("[A: {A}, R: {R}, G: {G}, B: {B}]")]
[StructLayout(LayoutKind.Sequential)]
[JsonConverter(typeof(ColorJsonConverter))]
public readonly struct Color : IEquatable<Color>, ISpanFormattable, IUtf8SpanFormattable, ISpanParsable<Color>
{
    #region Constants

    // Half a step of an 8-bit channel
    private const float DEFAULT_TOLERANCE = 1.0f / 512.0f;

    private static readonly Color TRANSPARENT = new(0f, 0f, 0f, 0f);

    // Takes the low byte of A, R, G, B in the order B, G, R, A, 255 is out of range and becomes 0
    private static readonly Vector128<byte> BGRA_SHUFFLE = Vector128.Create((byte)12, 8, 4, 0, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255);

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
    /// </summary>
    /// <remarks>
    /// Values outside of [0..1] are clamped, NaN becomes 0.
    /// Use <see cref="FromRgb"/> or <see cref="FromArgb"/> for byte values.
    /// </remarks>
    /// <param name="a">The alpha component value of this <see cref="Color"/>.</param>
    /// <param name="r">The red component value of this <see cref="Color"/>.</param>
    /// <param name="g">The green component value of this <see cref="Color"/>.</param>
    /// <param name="b">The blue component value of this <see cref="Color"/>.</param>
    public Color(float a, float r, float g, float b)
    {
        this = FromVector128(Vector128.Create(a, r, g, b));
    }

    /// <summary>
    /// Not supported, integers are no percentages.
    /// </summary>
    /// <remarks>
    /// Use <see cref="FromArgb"/> for byte values or pass floats like <c>1f</c> for percentages.
    /// </remarks>
    /// <param name="a">The alpha component value.</param>
    /// <param name="r">The red component value.</param>
    /// <param name="g">The green component value.</param>
    /// <param name="b">The blue component value.</param>
    [Obsolete("Integers are no percentages. Use Color.FromArgb for byte values or pass floats like 1f for percentages.", true)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public Color(int a, int r, int g, int b) => throw new NotSupportedException();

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
    {
        // Same division as GetPercentageFromByteValue, so the results stay in range
        return FromVector128Unclamped(Vector128.ConvertToSingle(Vector128.Create((int)a, r, g, b)) / Vector128.Create(255.0f));
    }

    /// <summary>
    /// Creates a new <see cref="Color"/> from RGB-percent values in the range [0..1].
    /// </summary>
    /// <param name="r">The red component value.</param>
    /// <param name="g">The green component value.</param>
    /// <param name="b">The blue component value.</param>
    /// <param name="alpha">The alpha component value.</param>
    /// <returns>The color created from the values.</returns>
    public static Color FromScRgb(float r, float g, float b, float alpha = 1.0f) => new(alpha, r, g, b);

    /// <summary>
    /// Creates a new <see cref="Color"/> from a HPPH color.
    /// </summary>
    /// <typeparam name="T">The type of the color.</typeparam>
    /// <param name="color">The color to convert.</param>
    /// <returns>The color created from the values.</returns>
    public static Color FromColor<T>(in T color)
        where T : struct, IColor
        => FromArgb(color.A, color.R, color.G, color.B);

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
        return FromVector128(blended.WithElement(0, resultAlpha));
    }

    /// <summary>
    /// Linearly interpolates between two colors.
    /// </summary>
    /// <remarks>
    /// The colors are interpolated premultiplied with their alpha.
    /// A fade to <see cref="Transparent"/> therefore only fades out and does not get darker.
    /// If both colors have the same alpha, this is the same as interpolating every component.
    /// </remarks>
    /// <param name="from">The color at <paramref name="t"/> = 0.</param>
    /// <param name="to">The color at <paramref name="t"/> = 1.</param>
    /// <param name="t">The interpolation factor. It is clamped to [0..1], NaN is taken as 0.</param>
    /// <returns>The interpolated color.</returns>
    public static Color Lerp(in Color from, in Color to, float t)
    {
        // NaN fails every comparison, negated it is taken as 0
        if (!(t > 0)) return from;
        if (t >= 1) return to;

        float fromWeight = from.A * (1.0f - t);
        float toWeight = to.A * t;
        float alpha = fromWeight + toWeight;
        if (alpha <= 0) return TRANSPARENT;

        Vector128<float> premultiplied = (from.AsVector128() * fromWeight) + (to.AsVector128() * toWeight);
        return FromVector128((premultiplied * (1.0f / alpha)).WithElement(0, alpha));
    }

    /// <summary>
    /// Creates a copy of this <see cref="Color"/> with the specified alpha value.
    /// </summary>
    /// <param name="a">The new alpha component value in the range [0..1].</param>
    /// <returns>The new color.</returns>
    public Color WithAlpha(float a) => FromVector128Unclamped(AsVector128().WithElement(0, a.Clamp(0, 1)));

    /// <summary>
    /// Converts this <see cref="Color"/> to a <see cref="ColorBGRA"/>.
    /// </summary>
    /// <remarks>
    /// The components are rounded to the nearest byte value.
    /// </remarks>
    /// <returns>The converted color.</returns>
    public ColorBGRA ToColorBGRA()
        => Unsafe.BitCast<uint, ColorBGRA>(Vector128.Shuffle(ColorSpanExtensions.ToByteRange(AsVector128()).AsByte(), BGRA_SHUFFLE).AsUInt32().ToScalar());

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

    /// <summary>
    /// Creates a new <see cref="Color"/> from a vector containing the components in the order A, R, G, B.
    /// </summary>
    /// <remarks>
    /// Values outside of [0..1] are clamped, NaN becomes 0.
    /// </remarks>
    /// <param name="vector">The vector containing the components.</param>
    /// <returns>The color created from the vector.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Color FromVector128(Vector128<float> vector)
        => FromVector128Unclamped(Vector128.Min(Vector128.MaxNumber(vector, Vector128<float>.Zero), Vector128<float>.One)); // MaxNumber takes the 0 over NaN

    // The components (A, R, G, B) need to be in [0..1] already
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Color FromVector128Unclamped(Vector128<float> vector) => Unsafe.BitCast<Vector128<float>, Color>(vector);

    /// <summary>
    /// Parses a <see cref="Color"/> from a hex string in the format "#RRGGBB" or "#AARRGGBB".
    /// </summary>
    /// <remarks>
    /// The leading '#' is optional.
    /// </remarks>
    /// <param name="s">The string to parse.</param>
    /// <param name="provider">Not used.</param>
    /// <returns>The parsed color.</returns>
    /// <exception cref="FormatException"><paramref name="s"/> is not a valid hex color.</exception>
    public static Color Parse(string s, IFormatProvider? provider = null)
    {
        ArgumentNullException.ThrowIfNull(s);

        return Parse(s.AsSpan(), provider);
    }

    /// <summary>
    /// Parses a <see cref="Color"/> from a hex string in the format "#RRGGBB" or "#AARRGGBB".
    /// </summary>
    /// <remarks>
    /// The leading '#' is optional.
    /// </remarks>
    /// <param name="s">The characters to parse.</param>
    /// <param name="provider">Not used.</param>
    /// <returns>The parsed color.</returns>
    /// <exception cref="FormatException"><paramref name="s"/> is not a valid hex color.</exception>
    public static Color Parse(ReadOnlySpan<char> s, IFormatProvider? provider = null)
    {
        if (!TryParse(s, provider, out Color result))
            throw new FormatException($"'{s}' is not a valid color. Expected '#RRGGBB' or '#AARRGGBB'.");

        return result;
    }

    /// <summary>
    /// Tries to parse a <see cref="Color"/> from a hex string in the format "#RRGGBB" or "#AARRGGBB".
    /// </summary>
    /// <remarks>
    /// The leading '#' is optional.
    /// </remarks>
    /// <param name="s">The string to parse.</param>
    /// <param name="result">The parsed color if parsing succeeded; otherwise <see cref="Transparent"/>.</param>
    /// <returns><c>true</c> if <paramref name="s"/> was parsed successfully; otherwise, <c>false</c>.</returns>
    public static bool TryParse(string? s, out Color result) => TryParse(s.AsSpan(), null, out result);

    /// <summary>
    /// Tries to parse a <see cref="Color"/> from a hex string in the format "#RRGGBB" or "#AARRGGBB".
    /// </summary>
    /// <remarks>
    /// The leading '#' is optional.
    /// </remarks>
    /// <param name="s">The string to parse.</param>
    /// <param name="provider">Not used.</param>
    /// <param name="result">The parsed color if parsing succeeded; otherwise <see cref="Transparent"/>.</param>
    /// <returns><c>true</c> if <paramref name="s"/> was parsed successfully; otherwise, <c>false</c>.</returns>
    public static bool TryParse(string? s, IFormatProvider? provider, out Color result) => TryParse(s.AsSpan(), provider, out result);

    /// <summary>
    /// Tries to parse a <see cref="Color"/> from a hex string in the format "#RRGGBB" or "#AARRGGBB".
    /// </summary>
    /// <remarks>
    /// The leading '#' is optional.
    /// </remarks>
    /// <param name="s">The characters to parse.</param>
    /// <param name="result">The parsed color if parsing succeeded; otherwise <see cref="Transparent"/>.</param>
    /// <returns><c>true</c> if <paramref name="s"/> was parsed successfully; otherwise, <c>false</c>.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, out Color result) => TryParse(s, null, out result);

    /// <summary>
    /// Tries to parse a <see cref="Color"/> from a hex string in the format "#RRGGBB" or "#AARRGGBB".
    /// </summary>
    /// <remarks>
    /// The leading '#' is optional.
    /// </remarks>
    /// <param name="s">The characters to parse.</param>
    /// <param name="provider">Not used.</param>
    /// <param name="result">The parsed color if parsing succeeded; otherwise <see cref="Transparent"/>.</param>
    /// <returns><c>true</c> if <paramref name="s"/> was parsed successfully; otherwise, <c>false</c>.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Color result)
    {
        result = default;

        if ((s.Length > 0) && (s[0] == '#'))
            s = s[1..];

        if ((s.Length != 6) && (s.Length != 8)) return false;

        Span<byte> data = stackalloc byte[4];
        if (Convert.FromHexString(s, data, out _, out int bytesWritten) != OperationStatus.Done) return false;

        result = (bytesWritten == 3) ? FromRgb(data[0], data[1], data[2]) : FromArgb(data[0], data[1], data[2], data[3]);
        return true;
    }

    /// <summary>
    /// Converts this <see cref="Color"/> to a hex string in the format "#AARRGGBB".
    /// </summary>
    /// <returns>The hex string of this <see cref="Color"/>. For example "#FFFF0000".</returns>
    public override string ToString() => ToString(null, null);

    /// <summary>
    /// Converts this <see cref="Color"/> to a string using the specified format.
    /// </summary>
    /// <param name="format">
    /// <c>null</c>, "" or "G" for the hex string "#AARRGGBB";
    /// "F" for the percentage values of the components, for example "[A: 1, R: 1, G: 0.5, B: 0]".
    /// </param>
    /// <param name="formatProvider">The provider used to format the percentage values. Not used for hex strings.</param>
    /// <returns>The string representation of this <see cref="Color"/>.</returns>
    /// <exception cref="FormatException"><paramref name="format"/> is not supported.</exception>
    public string ToString(string? format, IFormatProvider? formatProvider = null)
        => IsPercentageFormat(format)
               ? string.Create(formatProvider, $"[A: {A}, R: {R}, G: {G}, B: {B}]")
               : string.Create(CultureInfo.InvariantCulture, $"#{this.A8:X2}{this.R8:X2}{this.G8:X2}{this.B8:X2}");

    /// <summary>
    /// Tries to format this <see cref="Color"/> into the provided span of characters.
    /// </summary>
    /// <param name="destination">The span to write to.</param>
    /// <param name="charsWritten">The number of characters written.</param>
    /// <param name="format">The format. See <see cref="ToString(string?, IFormatProvider?)"/>.</param>
    /// <param name="provider">The provider used to format the percentage values. Not used for hex strings.</param>
    /// <returns><c>true</c> if the formatting was successful; otherwise, <c>false</c>.</returns>
    /// <exception cref="FormatException"><paramref name="format"/> is not supported.</exception>
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format = default, IFormatProvider? provider = null)
        => IsPercentageFormat(format)
               ? destination.TryWrite(provider, $"[A: {A}, R: {R}, G: {G}, B: {B}]", out charsWritten)
               : destination.TryWrite(CultureInfo.InvariantCulture, $"#{this.A8:X2}{this.R8:X2}{this.G8:X2}{this.B8:X2}", out charsWritten);

    /// <summary>
    /// Tries to format this <see cref="Color"/> as UTF-8 into the provided span of bytes.
    /// </summary>
    /// <param name="utf8Destination">The span to write to.</param>
    /// <param name="bytesWritten">The number of bytes written.</param>
    /// <param name="format">The format. See <see cref="ToString(string?, IFormatProvider?)"/>.</param>
    /// <param name="provider">The provider used to format the percentage values. Not used for hex strings.</param>
    /// <returns><c>true</c> if the formatting was successful; otherwise, <c>false</c>.</returns>
    /// <exception cref="FormatException"><paramref name="format"/> is not supported.</exception>
    public bool TryFormat(Span<byte> utf8Destination, out int bytesWritten, ReadOnlySpan<char> format = default, IFormatProvider? provider = null)
        => IsPercentageFormat(format)
               ? Utf8.TryWrite(utf8Destination, provider, $"[A: {A}, R: {R}, G: {G}, B: {B}]", out bytesWritten)
               : Utf8.TryWrite(utf8Destination, CultureInfo.InvariantCulture, $"#{this.A8:X2}{this.R8:X2}{this.G8:X2}{this.B8:X2}", out bytesWritten);

    private static bool IsPercentageFormat(ReadOnlySpan<char> format)
    {
        if (format.IsEmpty || (format is "G" or "g")) return false;
        if (format is "F" or "f") return true;

        throw new FormatException($"The format '{format}' is not supported.");
    }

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