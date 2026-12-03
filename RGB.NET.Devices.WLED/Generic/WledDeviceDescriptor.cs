using System;
using System.Linq;
using System.Net;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.WLED.API;

namespace RGB.NET.Devices.WLED;

/// <inheritdoc />
/// <summary>
/// Represents the description of a WLED-device.
/// </summary>
/// <remarks>
/// The hardware key is the MAC address of the device "mac:{12 hex digits}", so it stays the same if its address changes.
/// Devices that do not report one are keyed by their configured address "address:{address}".
/// </remarks>
public sealed record WledDeviceDescriptor : DeviceDescriptor
{
    #region Constants

    private const string DEFAULT_NAME = "WLED";

    /// <summary>
    /// The highest number of LEDs a device can have, limited by the stripe <see cref="LedId"/>s.
    /// </summary>
    internal const int MAX_LEDS = (LedId.LedStripe2048 - LedId.LedStripe1) + 1;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the configured address of the device.
    /// </summary>
    public string Address { get; }

    /// <summary>
    /// Gets the MAC address of the device as 12 lowercase hex digits.
    /// </summary>
    /// <remarks>
    /// <c>null</c> if the device did not report one.
    /// </remarks>
    public string? MacAddress { get; }

    /// <summary>
    /// Gets the number of LEDs of the device.
    /// </summary>
    public int LedCount { get; }

    /// <summary>
    /// Gets the number of LEDs the device reported.
    /// </summary>
    /// <remarks>
    /// It is higher than <see cref="LedCount"/> if the device has more than <see cref="MAX_LEDS"/>.
    /// </remarks>
    internal int ReportedLedCount { get; }

    /// <summary>
    /// Gets the endpoint the device receives DDP on.
    /// </summary>
    internal IPEndPoint EndPoint { get; }

    #endregion

    #region Constructors

    internal WledDeviceDescriptor(string provider, WledDeviceDefinition definition, WledInfo info, IPEndPoint endPoint)
        : this(provider, definition, NormalizeMacAddress(info.MacAddress), info, endPoint)
    { }

    private WledDeviceDescriptor(string provider, WledDeviceDefinition definition, string? macAddress, WledInfo info, IPEndPoint endPoint)
        : base(new DeviceId(provider, GetHardwareKey(definition.Address, macAddress)), RGBDeviceType.LedStripe,
               definition.Manufacturer ?? GetName(info.Brand), definition.Model ?? GetName(info.Name))
    {
        this.Address = definition.Address;
        this.MacAddress = macAddress;
        this.ReportedLedCount = info.Leds.Count;
        this.LedCount = Math.Clamp(info.Leds.Count, 0, MAX_LEDS);
        this.EndPoint = endPoint;

        LedSignature = LedSetSignature.From([.. Enumerable.Range(0, LedCount).Select(x => LedId.LedStripe1 + x)]);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Gets the hardware key of the device with the specified address and MAC address.
    /// </summary>
    /// <param name="address">The configured address of the device.</param>
    /// <param name="macAddress">The normalized MAC address, see <see cref="NormalizeMacAddress"/>.</param>
    /// <returns>The hardware key.</returns>
    internal static string GetHardwareKey(string address, string? macAddress)
        => macAddress == null ? $"address:{address.ToLowerInvariant()}" : $"mac:{macAddress}";

    /// <summary>
    /// Normalizes the specified MAC address to 12 lowercase hex digits.
    /// </summary>
    /// <param name="macAddress">The MAC address reported by the device.</param>
    /// <returns>The normalized MAC address, <c>null</c> if it is not a valid one.</returns>
    internal static string? NormalizeMacAddress(string? macAddress)
    {
        if (string.IsNullOrWhiteSpace(macAddress)) return null;

        string normalized = macAddress.Replace(":", "").Replace("-", "").ToLowerInvariant();
        if ((normalized.Length != 12) || !normalized.All(char.IsAsciiHexDigit)) return null;

        // A device without a network interface reports zeros
        return normalized.All(x => x == '0') ? null : normalized;
    }

    private static string GetName(string? name) => string.IsNullOrWhiteSpace(name) ? DEFAULT_NAME : name;

    #endregion
}
