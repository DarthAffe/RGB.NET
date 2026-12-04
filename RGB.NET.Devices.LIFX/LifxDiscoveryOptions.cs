namespace RGB.NET.Devices.LIFX;

/// <summary>
/// Represents the options for searching LIFX-devices in the network.
/// </summary>
public sealed class LifxDiscoveryOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets a bool indicating whether the provider searches for devices.
    /// </summary>
    /// <remarks>
    /// If <c>true</c> every device answering is driven, together with the configured ones.
    /// The search is repeated every <see cref="RGB.NET.Core.DeviceWatchOptions.PollInterval"/>.
    /// </remarks>
    public bool Enabled { get; set; }

    /// <summary>
    /// Gets or sets the IPv4 address the search is sent to.
    /// </summary>
    /// <remarks>
    /// By default it is the broadcast address of the local network. The broadcast address of another network, like "192.168.1.255", searches there.
    /// </remarks>
    public string Address { get; set; } = "255.255.255.255";

    /// <summary>
    /// Gets or sets the port the search is sent to.
    /// </summary>
    public int Port { get; set; } = LifxPacket.DEFAULT_PORT;

    #endregion

    #region Methods

    internal LifxDiscoveryOptions Clone() => (LifxDiscoveryOptions)MemberwiseClone();

    #endregion
}
