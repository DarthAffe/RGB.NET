// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Linq;
using System.Text.Json.Serialization;

namespace RGB.NET.Core;

/// <summary>
/// Represents the identity of a device.
/// </summary>
/// <remarks>
/// It is meant to be used to persist settings and layouts.
/// How stable it is across replugs, reboots and plug order depends on what the provider can read from the device. Each provider describes its hardware key on its descriptor.
/// The string representation is "Provider:HardwareKey", for example "RGB.NET:serial:1A2B3C". It is also used for JSON, including dictionary keys.
/// Both parts are compared ordinal (case-sensitive), so providers have to create their keys in a normalized form.
/// <c>default(DeviceId)</c> is not a valid id, it is written as <c>null</c> in JSON.
/// </remarks>
[JsonConverter(typeof(DeviceIdJsonConverter))]
public readonly record struct DeviceId : ISpanFormattable, ISpanParsable<DeviceId>
{
    #region Constants

    private const char SEPARATOR = ':';

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the name of the provider the device belongs to.
    /// </summary>
    public string Provider { get; }

    /// <summary>
    /// Gets the key identifying the device inside its provider.
    /// </summary>
    public string HardwareKey { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="DeviceId"/> struct.
    /// </summary>
    /// <param name="provider">The name of the provider the device belongs to. It cannot contain ':'.</param>
    /// <param name="hardwareKey">The key identifying the device inside its provider.</param>
    /// <exception cref="ArgumentNullException"><paramref name="provider"/> or <paramref name="hardwareKey"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="provider"/> or <paramref name="hardwareKey"/> is empty, consists only of white-space or contains control characters, or <paramref name="provider"/> contains ':'.
    /// </exception>
    public DeviceId(string provider, string hardwareKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);
        ArgumentException.ThrowIfNullOrWhiteSpace(hardwareKey);
        if (provider.Contains(SEPARATOR)) throw new ArgumentException($"The provider name cannot contain '{SEPARATOR}'.", nameof(provider));
        if (ContainsControlCharacters(provider)) throw new ArgumentException("The provider name cannot contain control characters.", nameof(provider));
        if (ContainsControlCharacters(hardwareKey)) throw new ArgumentException("The hardware key cannot contain control characters.", nameof(hardwareKey));

        this.Provider = provider;
        this.HardwareKey = hardwareKey;
    }

    #endregion

    #region Methods

    // Same ranges as char.IsControl
    private static bool ContainsControlCharacters(ReadOnlySpan<char> value)
        => value.ContainsAnyInRange('\u0000', '\u001F') || value.ContainsAnyInRange('\u007F', '\u009F');

    private static bool IsValidPart(ReadOnlySpan<char> value) => !value.IsWhiteSpace() && !ContainsControlCharacters(value);

    /// <summary>
    /// Checks whether the specified value can be used as hardware key.
    /// </summary>
    /// <remarks>
    /// Providers should check everything a device reports before using it, a broken serial number would otherwise fail the constructor.
    /// </remarks>
    /// <param name="value">The value to check.</param>
    /// <returns><c>true</c> if the value is not empty, not only white-space and contains no control characters; otherwise, <c>false</c>.</returns>
    public static bool IsValidHardwareKey(ReadOnlySpan<char> value) => IsValidPart(value);

    /// <summary>
    /// Removes the control characters from the specified value, so it can be used as part of a hardware key.
    /// </summary>
    /// <param name="value">The value, for example the name a device reports.</param>
    /// <returns>The value without control characters. It can be empty.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <c>null</c>.</exception>
    public static string RemoveControlCharacters(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        return ContainsControlCharacters(value) ? string.Concat(value.Where(x => !char.IsControl(x))) : value;
    }

    /// <summary>
    /// Parses a <see cref="DeviceId"/> from its string representation "Provider:HardwareKey".
    /// </summary>
    /// <param name="s">The string to parse.</param>
    /// <param name="provider">Not used.</param>
    /// <returns>The parsed id.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <c>null</c>.</exception>
    /// <exception cref="FormatException"><paramref name="s"/> is not a valid device id.</exception>
    public static DeviceId Parse(string s, IFormatProvider? provider = null)
    {
        ArgumentNullException.ThrowIfNull(s);

        return Parse(s.AsSpan(), provider);
    }

    /// <summary>
    /// Parses a <see cref="DeviceId"/> from its string representation "Provider:HardwareKey".
    /// </summary>
    /// <param name="s">The characters to parse.</param>
    /// <param name="provider">Not used.</param>
    /// <returns>The parsed id.</returns>
    /// <exception cref="FormatException"><paramref name="s"/> is not a valid device id.</exception>
    public static DeviceId Parse(ReadOnlySpan<char> s, IFormatProvider? provider = null)
    {
        if (!TryParse(s, provider, out DeviceId id))
            throw new FormatException($"'{s}' is not a valid device id. Expected 'Provider:HardwareKey'.");

        return id;
    }

    /// <summary>
    /// Tries to parse a <see cref="DeviceId"/> from its string representation "Provider:HardwareKey".
    /// </summary>
    /// <param name="s">The string to parse.</param>
    /// <param name="result">The parsed id if parsing succeeded; otherwise <c>default</c>.</param>
    /// <returns><c>true</c> if <paramref name="s"/> was parsed successfully; otherwise, <c>false</c>.</returns>
    public static bool TryParse(string? s, out DeviceId result) => TryParse(s, null, out result);

    /// <summary>
    /// Tries to parse a <see cref="DeviceId"/> from its string representation "Provider:HardwareKey".
    /// </summary>
    /// <param name="s">The string to parse.</param>
    /// <param name="provider">Not used.</param>
    /// <param name="result">The parsed id if parsing succeeded; otherwise <c>default</c>.</param>
    /// <returns><c>true</c> if <paramref name="s"/> was parsed successfully; otherwise, <c>false</c>.</returns>
    public static bool TryParse(string? s, IFormatProvider? provider, out DeviceId result)
    {
        result = default;
        return (s != null) && TryParse(s.AsSpan(), provider, out result);
    }

    /// <summary>
    /// Tries to parse a <see cref="DeviceId"/> from its string representation "Provider:HardwareKey".
    /// </summary>
    /// <param name="s">The characters to parse.</param>
    /// <param name="result">The parsed id if parsing succeeded; otherwise <c>default</c>.</param>
    /// <returns><c>true</c> if <paramref name="s"/> was parsed successfully; otherwise, <c>false</c>.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, out DeviceId result) => TryParse(s, null, out result);

    /// <summary>
    /// Tries to parse a <see cref="DeviceId"/> from its string representation "Provider:HardwareKey".
    /// </summary>
    /// <param name="s">The characters to parse.</param>
    /// <param name="provider">Not used.</param>
    /// <param name="result">The parsed id if parsing succeeded; otherwise <c>default</c>.</param>
    /// <returns><c>true</c> if <paramref name="s"/> was parsed successfully; otherwise, <c>false</c>.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out DeviceId result)
    {
        result = default;

        // The provider cannot contain the separator, so the first one splits
        int separatorIndex = s.IndexOf(SEPARATOR);
        if (separatorIndex < 0) return false;

        ReadOnlySpan<char> providerName = s[..separatorIndex];
        ReadOnlySpan<char> hardwareKey = s[(separatorIndex + 1)..];
        if (!IsValidPart(providerName) || !IsValidPart(hardwareKey)) return false;

        result = new DeviceId(providerName.ToString(), hardwareKey.ToString());
        return true;
    }

    /// <summary>
    /// Converts this <see cref="DeviceId"/> to its string representation "Provider:HardwareKey".
    /// </summary>
    /// <returns>The string representation of this <see cref="DeviceId"/>.</returns>
    public override string ToString() => $"{Provider}{SEPARATOR}{HardwareKey}";

    /// <summary>
    /// Converts this <see cref="DeviceId"/> to its string representation "Provider:HardwareKey".
    /// </summary>
    /// <param name="format"><c>null</c>, "" or "G", there are no other formats.</param>
    /// <param name="formatProvider">Not used.</param>
    /// <returns>The string representation of this <see cref="DeviceId"/>.</returns>
    /// <exception cref="FormatException"><paramref name="format"/> is not supported.</exception>
    public string ToString(string? format, IFormatProvider? formatProvider = null)
    {
        ThrowIfUnsupportedFormat(format);
        return ToString();
    }

    /// <summary>
    /// Tries to format this <see cref="DeviceId"/> as "Provider:HardwareKey" into the provided span of characters.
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
        return destination.TryWrite($"{Provider}{SEPARATOR}{HardwareKey}", out charsWritten);
    }

    private static void ThrowIfUnsupportedFormat(ReadOnlySpan<char> format)
    {
        if (!format.IsEmpty && (format is not ("G" or "g")))
            throw new FormatException($"The format '{format}' is not supported.");
    }

    #endregion
}
