// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;

namespace RGB.NET.Core;

/// <summary>
/// Represents the stable identity of a device. It stays the same across replugs, reboots and plug order and is meant to be used to persist settings and layouts.
/// </summary>
/// <remarks>
/// The string representation is "Provider:HardwareKey", for example "RGB.NET:serial:1A2B3C".
/// Both parts are compared ordinal (case-sensitive), so providers have to create their keys in a normalized form.
/// <c>default(DeviceId)</c> is not a valid id.
/// </remarks>
public readonly record struct DeviceId
{
    #region Constants

    private const char SEPARATOR = ':';

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the name of the provider the device belongs to, for example "RGB.NET".
    /// </summary>
    public string Provider { get; }

    /// <summary>
    /// Gets the key identifying the device inside its provider, for example "serial:1A2B3C".
    /// </summary>
    public string HardwareKey { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="DeviceId"/> struct.
    /// </summary>
    /// <param name="provider">The name of the provider the device belongs to. It can't contain ':'.</param>
    /// <param name="hardwareKey">The key identifying the device inside its provider.</param>
    /// <exception cref="ArgumentNullException"><paramref name="provider"/> or <paramref name="hardwareKey"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentException"><paramref name="provider"/> or <paramref name="hardwareKey"/> is empty, or <paramref name="provider"/> contains ':'.</exception>
    public DeviceId(string provider, string hardwareKey)
    {
        ArgumentException.ThrowIfNullOrEmpty(provider);
        ArgumentException.ThrowIfNullOrEmpty(hardwareKey);
        if (provider.Contains(SEPARATOR)) throw new ArgumentException($"The provider name can't contain '{SEPARATOR}'.", nameof(provider));

        this.Provider = provider;
        this.HardwareKey = hardwareKey;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Parses a <see cref="DeviceId"/> from its string representation "Provider:HardwareKey".
    /// </summary>
    /// <param name="value">The string to parse.</param>
    /// <returns>The parsed id.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <c>null</c>.</exception>
    /// <exception cref="FormatException"><paramref name="value"/> is not a valid device id.</exception>
    public static DeviceId Parse(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        if (!TryParse(value, out DeviceId id))
            throw new FormatException($"'{value}' is not a valid device id. Expected 'Provider:HardwareKey'.");

        return id;
    }

    /// <summary>
    /// Tries to parse a <see cref="DeviceId"/> from its string representation "Provider:HardwareKey".
    /// </summary>
    /// <param name="value">The string to parse.</param>
    /// <param name="id">The parsed id if parsing succeeded; otherwise <c>default</c>.</param>
    /// <returns><c>true</c> if <paramref name="value"/> was parsed successfully; otherwise, <c>false</c>.</returns>
    public static bool TryParse(string? value, out DeviceId id)
    {
        id = default;
        if (value == null) return false;

        // the provider can't contain the separator, so the first one splits
        int separatorIndex = value.IndexOf(SEPARATOR);
        if ((separatorIndex <= 0) || (separatorIndex == (value.Length - 1))) return false;

        id = new DeviceId(value[..separatorIndex], value[(separatorIndex + 1)..]);
        return true;
    }

    /// <summary>
    /// Converts this <see cref="DeviceId"/> to its string representation "Provider:HardwareKey".
    /// </summary>
    /// <returns>The string representation of this <see cref="DeviceId"/>.</returns>
    public override string ToString() => $"{Provider}{SEPARATOR}{HardwareKey}";

    #endregion
}
