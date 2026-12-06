// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using RGB.NET.Core;

namespace RGB.NET.Devices.DDP;

/// <summary>
/// Represents the configuration of a LED strip controlled through DDP.
/// </summary>
/// <remarks>
/// Several devices can share a receiver, as long as their LEDs do not overlap. <see cref="Offset"/> sets where on the receiver a device starts.
/// </remarks>
/// <param name="hostname">The host name or IP address of the receiver.</param>
/// <param name="ledCount">The number of LEDs of the device, up to <see cref="MAX_LEDS"/>.</param>
public sealed class DdpDeviceDefinition(string hostname, int ledCount)
{
    #region Constants

    /// <summary>
    /// The port DDP-receivers listen on by default.
    /// </summary>
    public const int DEFAULT_PORT = DdpFrame.DEFAULT_PORT;

    /// <summary>
    /// The highest number of LEDs a device can have, limited by the stripe <see cref="LedId"/>s.
    /// </summary>
    public const int MAX_LEDS = (LedId.LedStripe2048 - LedId.LedStripe1) + 1;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the host name or IP address of the receiver.
    /// </summary>
    public string Hostname { get; } = hostname;

    /// <summary>
    /// Gets the number of LEDs of the device.
    /// </summary>
    public int LedCount { get; } = ledCount;

    /// <summary>
    /// Gets the port the receiver listens on.
    /// </summary>
    public int Port { get; init; } = DEFAULT_PORT;

    /// <summary>
    /// Gets the index of the first LED of the device on the receiver.
    /// </summary>
    public int Offset { get; init; }

    /// <summary>
    /// Gets the <see cref="RGBDeviceType" /> of the device.
    /// </summary>
    public RGBDeviceType DeviceType { get; init; } = RGBDeviceType.LedStripe;

    /// <summary>
    /// Gets the manufacturer of the device.
    /// </summary>
    public string Manufacturer { get; init; } = "Unknown";

    /// <summary>
    /// Gets the model of the device.
    /// </summary>
    public string Model { get; init; } = "Generic DDP-Device";

    #endregion

    #region Methods

    /// <summary>
    /// Checks the configuration.
    /// </summary>
    /// <returns>The first problem of the configuration or <c>null</c> if it is valid.</returns>
    internal OptionsProblem? GetProblem()
    {
        if (string.IsNullOrWhiteSpace(Hostname) || (Uri.CheckHostName(Hostname) == UriHostNameType.Unknown)) return Invalid(nameof(Hostname), $"'{Hostname}' is not a host name or IP address.");
        if ((Port <= 0) || (Port > ushort.MaxValue)) return Invalid(nameof(Port), $"The port {Port} of '{Hostname}' is invalid.");
        if ((LedCount < 1) || (LedCount > MAX_LEDS)) return Invalid(nameof(LedCount), $"The device '{Model}' at '{Hostname}' needs between 1 and {MAX_LEDS} LEDs.");

        // The offset of a packet counts bytes and has 4 bytes
        if ((Offset < 0) || (((Offset + (long)LedCount) * 3) > uint.MaxValue)) return Invalid(nameof(Offset), $"The offset {Offset} of the device '{Model}' at '{Hostname}' is invalid.");
        if (Manufacturer == null) return Invalid(nameof(Manufacturer), $"The {nameof(Manufacturer)} of the device at '{Hostname}' cannot be null.");
        if (Model == null) return Invalid(nameof(Model), $"The {nameof(Model)} of the device at '{Hostname}' cannot be null.");
        return null;
    }

    private OptionsProblem Invalid(string property, string message) => new(this, property, message);

    #endregion
}
