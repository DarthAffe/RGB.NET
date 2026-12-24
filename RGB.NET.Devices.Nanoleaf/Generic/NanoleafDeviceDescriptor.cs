using System;
using System.Collections.Immutable;
using System.Net;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Nanoleaf;

/// <inheritdoc />
/// <summary>
/// Represents the description of a Nanoleaf-device.
/// </summary>
/// <remarks>
/// The hardware key is the serial number of the device "serial:{serial number}", so it stays the same if its address changes.
/// Devices that do not report one are keyed by their configured address "address:{address}".
/// The LED signature covers the placement of the panels, so a device whose panels are moved in the Nanoleaf app is replaced.
/// </remarks>
public sealed record NanoleafDeviceDescriptor : DeviceDescriptor
{
    #region Constants

    private const string DEFAULT_MANUFACTURER = "Nanoleaf";

    /// <summary>
    /// The highest number of panels a device can have, limited by the custom <see cref="LedId"/>s.
    /// </summary>
    internal const int MAX_PANELS = (LedId.Custom1024 - LedId.Custom1) + 1;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the configured address of the device.
    /// </summary>
    public string Address { get; }

    /// <summary>
    /// Gets the serial number of the device.
    /// </summary>
    /// <remarks>
    /// <c>null</c> if the device did not report one.
    /// </remarks>
    public string? SerialNumber { get; }

    /// <summary>
    /// Gets the model number of the device, like "NL22" for Light Panels or "NL29" for Canvas.
    /// </summary>
    public string ModelNumber { get; }

    /// <summary>
    /// Gets the version of the firmware of the device.
    /// </summary>
    public string FirmwareVersion { get; }

    /// <summary>
    /// Gets the number of lit panels of the device.
    /// </summary>
    public int PanelCount => Panels.Length;

    /// <summary>
    /// Gets the lit panels of the device, ordered by their id.
    /// </summary>
    internal ImmutableArray<NanoleafPanel> Panels { get; }

    /// <summary>
    /// Gets the number of lit panels the device reported.
    /// </summary>
    /// <remarks>
    /// It is higher than <see cref="PanelCount"/> if the device has more than <see cref="MAX_PANELS"/>.
    /// </remarks>
    internal int ReportedPanelCount { get; }

    /// <summary>
    /// Gets the address of the API of the device with its auth token.
    /// </summary>
    internal Uri ApiAddress { get; }

    /// <summary>
    /// Gets the IPv4 address of the device.
    /// </summary>
    internal IPAddress IPAddress { get; }

    /// <summary>
    /// Gets what the device shows.
    /// </summary>
    internal NanoleafPreviousState State { get; }

    #endregion

    #region Constructors

    internal NanoleafDeviceDescriptor(string provider, NanoleafDeviceDefinition definition, NanoleafInfo info, Uri apiAddress, IPAddress ipAddress)
        : this(provider, definition, NormalizeSerialNumber(info.SerialNumber), info, apiAddress, ipAddress)
    { }

    private NanoleafDeviceDescriptor(string provider, NanoleafDeviceDefinition definition, string? serialNumber, NanoleafInfo info, Uri apiAddress, IPAddress ipAddress)
        : base(new DeviceId(provider, GetHardwareKey(definition.Address, serialNumber)), RGBDeviceType.Art,
               definition.Manufacturer ?? GetName(info.Manufacturer, DEFAULT_MANUFACTURER), definition.Model ?? GetName(info.Name, GetName(info.Model, DEFAULT_MANUFACTURER)))
    {
        this.Address = definition.Address;
        this.SerialNumber = serialNumber;
        this.ModelNumber = info.Model ?? "";
        this.FirmwareVersion = info.FirmwareVersion ?? "";
        this.ApiAddress = apiAddress;
        this.IPAddress = ipAddress;
        this.State = NanoleafPreviousState.From(info);

        Panels = NanoleafPanel.FromLayout(info.PanelLayout ?? new NanoleafPanelLayout(), MAX_PANELS, out int litCount);
        ReportedPanelCount = litCount;

        LedMapping<NanoleafPanel> mapping = [];
        for (int i = 0; i < Panels.Length; i++)
            mapping.Add(LedId.Custom1 + i, Panels[i]);

        LedSignature = LedSetSignature.From(mapping);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Gets the hardware key of the device with the specified address and serial number.
    /// </summary>
    /// <param name="address">The configured address of the device.</param>
    /// <param name="serialNumber">The normalized serial number, see <see cref="NormalizeSerialNumber"/>.</param>
    /// <returns>The hardware key.</returns>
    internal static string GetHardwareKey(string address, string? serialNumber)
        => serialNumber == null ? $"address:{address.ToLowerInvariant()}" : $"serial:{serialNumber}";

    /// <summary>
    /// Normalizes the specified serial number.
    /// </summary>
    /// <param name="serialNumber">The serial number reported by the device.</param>
    /// <returns>The serial number in upper case, <c>null</c> if it is empty or contains control characters.</returns>
    internal static string? NormalizeSerialNumber(string? serialNumber)
    {
        string? trimmed = serialNumber?.Trim();
        return DeviceId.IsValidHardwareKey(trimmed) ? trimmed!.ToUpperInvariant() : null;
    }

    private static string GetName(string? name, string fallback) => string.IsNullOrWhiteSpace(name) ? fallback : name;

    #endregion
}
