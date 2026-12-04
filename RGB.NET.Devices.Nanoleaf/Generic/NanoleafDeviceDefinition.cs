namespace RGB.NET.Devices.Nanoleaf;

/// <summary>
/// Represents the configuration of a Nanoleaf-device.
/// </summary>
/// <param name="address">The host name or IPv4 address of the device, optionally with the port of its Open API, for example "nanoleaf-canvas.local" or "192.168.0.42:16021".</param>
/// <param name="authToken">The auth token of the device, see <see cref="NanoleafAuthorization.RequestTokenAsync"/>.</param>
/// <param name="manufacturer">The manufacturer the device is shown with. If <c>null</c> the manufacturer reported by the device is used.</param>
/// <param name="model">The model the device is shown with. If <c>null</c> the name set in the Nanoleaf app is used.</param>
public sealed class NanoleafDeviceDefinition(string address, string authToken, string? manufacturer = null, string? model = null)
{
    #region Properties & Fields

    /// <summary>
    /// Gets the host name or IPv4 address of the device, optionally with the port of its Open API.
    /// </summary>
    /// <remarks>
    /// The port is 16021 if none is specified.
    /// </remarks>
    public string Address { get; } = address;

    /// <summary>
    /// Gets the auth token of the device.
    /// </summary>
    public string AuthToken { get; } = authToken;

    /// <summary>
    /// Gets the manufacturer the device is shown with.
    /// </summary>
    /// <remarks>
    /// If <c>null</c> the manufacturer reported by the device is used.
    /// </remarks>
    public string? Manufacturer { get; } = manufacturer;

    /// <summary>
    /// Gets the model the device is shown with.
    /// </summary>
    /// <remarks>
    /// If <c>null</c> the name set in the Nanoleaf app is used.
    /// </remarks>
    public string? Model { get; } = model;

    #endregion
}
