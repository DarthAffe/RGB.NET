using System;
using System.Collections.Immutable;
using System.Net;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.PhilipsHue;

/// <inheritdoc />
/// <summary>
/// Represents the description of an entertainment configuration of a bridge.
/// </summary>
/// <remarks>
/// The hardware key is the id of the bridge and the id of the configuration "bridge:{bridge id}:{configuration id}", so it stays the same if the address of the bridge changes.
/// The LED signature covers the positions of the channels, so a configuration whose lights are moved in the Hue app is replaced.
/// </remarks>
public sealed record PhilipsHueDeviceDescriptor : DeviceDescriptor
{
    #region Constants

    private const string DEFAULT_MANUFACTURER = "Philips Hue";
    private const string DEFAULT_NAME = "Entertainment area";

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the configured address of the bridge.
    /// </summary>
    public string Address { get; }

    /// <summary>
    /// Gets the id of the bridge, like "001788fffe4a5b6c".
    /// </summary>
    public string BridgeId { get; }

    /// <summary>
    /// Gets the id of the entertainment configuration.
    /// </summary>
    public string EntertainmentConfigurationId { get; }

    /// <summary>
    /// Gets the number of channels of the entertainment configuration.
    /// </summary>
    public int ChannelCount => Channels.Length;

    /// <summary>
    /// Gets the channels, ordered by their id.
    /// </summary>
    internal ImmutableArray<PhilipsHueChannel> Channels { get; }

    /// <summary>
    /// Gets a value indicating whether an application streams to the configuration.
    /// </summary>
    internal bool IsStreaming { get; }

    /// <summary>
    /// Gets the application key.
    /// </summary>
    internal string ApplicationKey { get; }

    /// <summary>
    /// Gets the decoded client key.
    /// </summary>
    internal byte[] ClientKey { get; }

    /// <summary>
    /// Gets the base address of the API of the bridge.
    /// </summary>
    internal Uri BaseAddress { get; }

    /// <summary>
    /// Gets the IPv4 address of the bridge.
    /// </summary>
    internal IPAddress IPAddress { get; }

    #endregion

    #region Constructors

    internal PhilipsHueDeviceDescriptor(string provider, PhilipsHueBridgeDefinition definition, byte[] clientKey, string bridgeId, string configurationId,
                                        PhilipsHueEntertainmentConfigurationResource configuration, Uri baseAddress, IPAddress ipAddress)
        : base(new DeviceId(provider, GetHardwareKey(bridgeId, configurationId)), RGBDeviceType.Unknown,
               definition.Manufacturer ?? DEFAULT_MANUFACTURER, definition.Model ?? GetName(configuration))
    {
        this.Address = definition.Address;
        this.BridgeId = bridgeId;
        this.EntertainmentConfigurationId = configurationId;
        this.ApplicationKey = definition.ApplicationKey;
        this.ClientKey = clientKey;
        this.IsStreaming = string.Equals(configuration.Status, PhilipsHueAPI.STATUS_ACTIVE, StringComparison.OrdinalIgnoreCase);
        this.BaseAddress = baseAddress;
        this.IPAddress = ipAddress;

        Channels = PhilipsHueChannel.FromResources(configuration.Channels);

        LedMapping<PhilipsHueChannel> mapping = [];
        foreach (PhilipsHueChannel channel in Channels)
            mapping.Add(LedId.Custom1 + channel.Id, channel);

        LedSignature = LedSetSignature.From(mapping);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Gets the hardware key of the entertainment configuration with the specified id on the bridge with the specified id.
    /// </summary>
    /// <param name="bridgeId">The id of the bridge in lower case.</param>
    /// <param name="configurationId">The normalized id of the configuration, see <see cref="NormalizeConfigurationId"/>.</param>
    /// <returns>The hardware key.</returns>
    internal static string GetHardwareKey(string bridgeId, string configurationId) => $"bridge:{bridgeId}:{configurationId}";

    /// <summary>
    /// Normalizes the specified id of an entertainment configuration.
    /// </summary>
    /// <param name="id">The id returned by the bridge.</param>
    /// <returns>The id as GUID in lower case with 36 characters, <c>null</c> if it is no GUID.</returns>
    internal static string? NormalizeConfigurationId(string? id) => Guid.TryParse(id, out Guid guid) ? guid.ToString("D") : null;

    /// <summary>
    /// Gets the name of the specified entertainment configuration set in the Hue app.
    /// </summary>
    /// <param name="configuration">The configuration.</param>
    /// <returns>The name.</returns>
    internal static string GetName(PhilipsHueEntertainmentConfigurationResource configuration)
        => !string.IsNullOrWhiteSpace(configuration.Metadata?.Name) ? configuration.Metadata.Name
         : !string.IsNullOrWhiteSpace(configuration.Name) ? configuration.Name
         : DEFAULT_NAME;

    #endregion
}
