namespace RGB.NET.Devices.CorsairLegacy;

/// <inheritdoc />
/// <summary>
/// Represents a generic information for a <see cref="CorsairMouseRGBDevice" />.
/// </summary>
public sealed class CorsairMouseRGBDeviceInfo : CorsairRGBDeviceInfo
{
    #region Properties & Fields

    /// <summary>
    /// Gets the physical layout of the mouse.
    /// </summary>
    public CorsairPhysicalMouseLayout PhysicalLayout { get; }

    #endregion

    #region Constructors

    /// <inheritdoc />
    /// <summary>
    /// Internal constructor of managed <see cref="CorsairMouseRGBDeviceInfo" />.
    /// </summary>
    /// <param name="descriptor">The description of the mouse.</param>
    /// <param name="deviceName">The unique name of the mouse.</param>
    internal CorsairMouseRGBDeviceInfo(CorsairDeviceDescriptor descriptor, string deviceName)
        : base(descriptor, deviceName)
    {
        this.PhysicalLayout = (CorsairPhysicalMouseLayout)descriptor.PhysicalLayout;
    }

    #endregion
}
