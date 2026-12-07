// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Globalization;
using System.Text.Json.Serialization;

namespace RGB.NET.Core;

/// <summary>
/// Represents the USB vendor and product id of a device.
/// </summary>
/// <remarks>
/// The string representation is "VVVV:PPPP" with 4 hexadecimal digits each, for example "1532:0257". It is also used for JSON, including dictionary keys.
/// Parsing ignores the case of the digits.
/// </remarks>
/// <param name="VendorId">The USB vendor id.</param>
/// <param name="ProductId">The USB product id.</param>
[JsonConverter(typeof(UsbIdJsonConverter))]
public readonly record struct UsbId(ushort VendorId, ushort ProductId) : ISpanFormattable, ISpanParsable<UsbId>
{
    #region Constants

    private const char SEPARATOR = ':';
    private const int DIGITS = 4;
    private const int LENGTH = (DIGITS * 2) + 1;

    #endregion

    #region Methods

    /// <summary>
    /// Creates a <see cref="UsbId"/> from ids stored as <see cref="int"/>, like the ones HID-libraries report.
    /// </summary>
    /// <param name="vendorId">The USB vendor id.</param>
    /// <param name="productId">The USB product id.</param>
    /// <returns>The USB id, or <c>null</c> if one of the ids is outside of the range [0..65535].</returns>
    public static UsbId? From(int vendorId, int productId)
        => ((uint)vendorId <= ushort.MaxValue) && ((uint)productId <= ushort.MaxValue) ? new UsbId((ushort)vendorId, (ushort)productId) : null;

    /// <summary>
    /// Parses a <see cref="UsbId"/> from its string representation "VVVV:PPPP".
    /// </summary>
    /// <param name="s">The string to parse.</param>
    /// <param name="provider">Not used.</param>
    /// <returns>The parsed id.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <c>null</c>.</exception>
    /// <exception cref="FormatException"><paramref name="s"/> is not a valid USB id.</exception>
    public static UsbId Parse(string s, IFormatProvider? provider = null)
    {
        ArgumentNullException.ThrowIfNull(s);

        return Parse(s.AsSpan(), provider);
    }

    /// <summary>
    /// Parses a <see cref="UsbId"/> from its string representation "VVVV:PPPP".
    /// </summary>
    /// <param name="s">The characters to parse.</param>
    /// <param name="provider">Not used.</param>
    /// <returns>The parsed id.</returns>
    /// <exception cref="FormatException"><paramref name="s"/> is not a valid USB id.</exception>
    public static UsbId Parse(ReadOnlySpan<char> s, IFormatProvider? provider = null)
    {
        if (!TryParse(s, provider, out UsbId id))
            throw new FormatException($"'{s}' is not a valid USB id. Expected 'VVVV:PPPP' with 4 hexadecimal digits each.");

        return id;
    }

    /// <summary>
    /// Tries to parse a <see cref="UsbId"/> from its string representation "VVVV:PPPP".
    /// </summary>
    /// <param name="s">The string to parse.</param>
    /// <param name="result">The parsed id if parsing succeeded; otherwise <c>default</c>.</param>
    /// <returns><c>true</c> if <paramref name="s"/> was parsed successfully; otherwise, <c>false</c>.</returns>
    public static bool TryParse(string? s, out UsbId result) => TryParse(s, null, out result);

    /// <summary>
    /// Tries to parse a <see cref="UsbId"/> from its string representation "VVVV:PPPP".
    /// </summary>
    /// <param name="s">The string to parse.</param>
    /// <param name="provider">Not used.</param>
    /// <param name="result">The parsed id if parsing succeeded; otherwise <c>default</c>.</param>
    /// <returns><c>true</c> if <paramref name="s"/> was parsed successfully; otherwise, <c>false</c>.</returns>
    public static bool TryParse(string? s, IFormatProvider? provider, out UsbId result)
    {
        result = default;
        return (s != null) && TryParse(s.AsSpan(), provider, out result);
    }

    /// <summary>
    /// Tries to parse a <see cref="UsbId"/> from its string representation "VVVV:PPPP".
    /// </summary>
    /// <param name="s">The characters to parse.</param>
    /// <param name="result">The parsed id if parsing succeeded; otherwise <c>default</c>.</param>
    /// <returns><c>true</c> if <paramref name="s"/> was parsed successfully; otherwise, <c>false</c>.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, out UsbId result) => TryParse(s, null, out result);

    /// <summary>
    /// Tries to parse a <see cref="UsbId"/> from its string representation "VVVV:PPPP".
    /// </summary>
    /// <param name="s">The characters to parse.</param>
    /// <param name="provider">Not used.</param>
    /// <param name="result">The parsed id if parsing succeeded; otherwise <c>default</c>.</param>
    /// <returns><c>true</c> if <paramref name="s"/> was parsed successfully; otherwise, <c>false</c>.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out UsbId result)
    {
        result = default;
        if ((s.Length != LENGTH) || (s[DIGITS] != SEPARATOR)) return false;

        if (!TryParsePart(s[..DIGITS], out ushort vendorId) || !TryParsePart(s[(DIGITS + 1)..], out ushort productId)) return false;

        result = new UsbId(vendorId, productId);
        return true;
    }

    // Only the digits, HexNumber would also allow white-space
    private static bool TryParsePart(ReadOnlySpan<char> s, out ushort value) => ushort.TryParse(s, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value);

    /// <summary>
    /// Converts this <see cref="UsbId"/> to its string representation "VVVV:PPPP".
    /// </summary>
    /// <returns>The string representation of this <see cref="UsbId"/>.</returns>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{VendorId:X4}{SEPARATOR}{ProductId:X4}");

    /// <summary>
    /// Converts this <see cref="UsbId"/> to its string representation "VVVV:PPPP".
    /// </summary>
    /// <param name="format"><c>null</c>, "" or "G", there are no other formats.</param>
    /// <param name="formatProvider">Not used.</param>
    /// <returns>The string representation of this <see cref="UsbId"/>.</returns>
    /// <exception cref="FormatException"><paramref name="format"/> is not supported.</exception>
    public string ToString(string? format, IFormatProvider? formatProvider = null)
    {
        ThrowIfUnsupportedFormat(format);
        return ToString();
    }

    /// <summary>
    /// Tries to format this <see cref="UsbId"/> as "VVVV:PPPP" into the provided span of characters.
    /// </summary>
    /// <param name="destination">The span to write to.</param>
    /// <param name="charsWritten">The number of characters written.</param>
    /// <param name="format"><c>null</c>, "" or "G", there are no other formats.</param>
    /// <param name="provider">Not used.</param>
    /// <returns><c>true</c> if the formatting was successful; otherwise, <c>false</c>.</returns>
    /// <exception cref="FormatException"><paramref name="format"/> is not supported.</exception>
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format = default, IFormatProvider? provider = null)
    {
        ThrowIfUnsupportedFormat(format);
        return destination.TryWrite(CultureInfo.InvariantCulture, $"{VendorId:X4}{SEPARATOR}{ProductId:X4}", out charsWritten);
    }

    private static void ThrowIfUnsupportedFormat(ReadOnlySpan<char> format)
    {
        if (!format.IsEmpty && (format is not ("G" or "g")))
            throw new FormatException($"The format '{format}' is not supported.");
    }

    #endregion
}
