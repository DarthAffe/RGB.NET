namespace RGB.NET.Devices.WLED;

/// <summary>
/// Represents the configuration of a WLED-device.
/// </summary>
/// <param name="address">The host name or IP address of the device, optionally with the port of its web server, for example "wled-desk.local" or "192.168.0.42:8080".</param>
/// <param name="manufacturer">The manufacturer the device is shown with. If <c>null</c> the brand reported by the device is used.</param>
/// <param name="model">The model the device is shown with. If <c>null</c> the name set in WLED is used.</param>
public sealed class WledDeviceDefinition(string address, string? manufacturer = null, string? model = null)
{
    #region Properties & Fields

    /// <summary>
    /// Gets the host name or IP address of the device, optionally with the port of its web server.
    /// </summary>
    public string Address { get; } = address;

    /// <summary>
    /// Gets the manufacturer the device is shown with.
    /// </summary>
    /// <remarks>
    /// If <c>null</c> the brand reported by the device is used.
    /// </remarks>
    public string? Manufacturer { get; } = manufacturer;

    /// <summary>
    /// Gets the model the device is shown with.
    /// </summary>
    /// <remarks>
    /// If <c>null</c> the name set in WLED is used.
    /// </remarks>
    public string? Model { get; } = model;

    #endregion
}
