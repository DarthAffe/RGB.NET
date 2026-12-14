namespace RGB.NET.Devices.PhilipsHue;

/// <summary>
/// Represents the configuration of a bridge and the entertainment configuration the provider streams to.
/// </summary>
/// <param name="address">The host name or IPv4 address of the bridge, optionally with the port of its API, for example "192.168.0.42".</param>
/// <param name="applicationKey">The application key, see <see cref="PhilipsHueBridge.RegisterAsync"/>.</param>
/// <param name="clientKey">The client key, see <see cref="PhilipsHueBridge.RegisterAsync"/>.</param>
/// <param name="entertainmentConfiguration">The id or the name of the entertainment configuration. If <c>null</c> the first by name is used, with a warning if the bridge has more than one.</param>
/// <param name="manufacturer">The manufacturer the device is shown with. If <c>null</c> "Philips Hue" is used.</param>
/// <param name="model">The model the device is shown with. If <c>null</c> the name of the entertainment configuration is used.</param>
public sealed class PhilipsHueBridgeDefinition(string address, string applicationKey, string clientKey, string? entertainmentConfiguration = null,
                                               string? manufacturer = null, string? model = null)
{
    #region Properties & Fields

    /// <summary>
    /// Gets the host name or IPv4 address of the bridge, optionally with the port of its API.
    /// </summary>
    /// <remarks>
    /// The port is 443 if none is specified. The stream always goes to UDP port 2100.
    /// </remarks>
    public string Address { get; } = address;

    /// <summary>
    /// Gets the application key.
    /// </summary>
    public string ApplicationKey { get; } = applicationKey;

    /// <summary>
    /// Gets the client key, 32 hex digits.
    /// </summary>
    public string ClientKey { get; } = clientKey;

    /// <summary>
    /// Gets the id or the name of the entertainment configuration, an entertainment area in the Hue app.
    /// </summary>
    /// <remarks>
    /// If <c>null</c> the first by name is used, with a warning if the bridge has more than one. See <see cref="PhilipsHueBridge.GetEntertainmentConfigurationsAsync"/>.
    /// </remarks>
    public string? EntertainmentConfiguration { get; } = entertainmentConfiguration;

    /// <summary>
    /// Gets the manufacturer the device is shown with.
    /// </summary>
    /// <remarks>
    /// If <c>null</c> "Philips Hue" is used.
    /// </remarks>
    public string? Manufacturer { get; } = manufacturer;

    /// <summary>
    /// Gets the model the device is shown with.
    /// </summary>
    /// <remarks>
    /// If <c>null</c> the name of the entertainment configuration is used.
    /// </remarks>
    public string? Model { get; } = model;

    #endregion
}
