using RGB.NET.Core;

namespace RGB.NET.Devices.CorsairLegacy;

/// <inheritdoc />
/// <summary>
/// Represents a generic information for a Corsair-<see cref="IRGBDevice" />.
/// </summary>
public class CorsairRGBDeviceInfo : IRGBDeviceInfo
{
    #region Properties & Fields

    /// <summary>
    /// Gets the corsair specific device type.
    /// </summary>
    /// <remarks>
    /// Devices connected to a channel have the type of their controller.
    /// </remarks>
    public CorsairDeviceType CorsairDeviceType { get; }

    /// <summary>
    /// Gets the type of the device connected to a channel, <c>null</c> if it is not connected to one.
    /// </summary>
    public CorsairChannelDeviceType? ChannelDeviceType { get; }

    /// <summary>
    /// Gets the index the CUE-SDK uses for the device.
    /// </summary>
    /// <remarks>
    /// Devices connected to a channel share it with their controller.
    /// </remarks>
    public int CorsairDeviceIndex { get; }

    /// <inheritdoc />
    public RGBDeviceType DeviceType { get; }

    /// <inheritdoc />
    public string DeviceName { get; }

    /// <inheritdoc />
    public string Manufacturer { get; }

    /// <inheritdoc />
    public string Model { get; }

    /// <summary>
    /// Gets the unique ID provided by the CUE-SDK.
    /// </summary>
    /// <remarks>
    /// Devices connected to a channel share it with their controller.
    /// </remarks>
    public string DeviceId { get; }

    /// <summary>
    /// Gets the amount of LEDs this device contains.
    /// </summary>
    public int LedCount { get; }

    /// <summary>
    /// Gets the index of the first LED of this device in the LEDs of the CUE device.
    /// </summary>
    public int LedOffset { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Internal constructor of managed <see cref="CorsairRGBDeviceInfo"/>.
    /// </summary>
    /// <param name="descriptor">The description of the device.</param>
    /// <param name="deviceName">The unique name of the device.</param>
    internal CorsairRGBDeviceInfo(CorsairDeviceDescriptor descriptor, string deviceName)
    {
        this.CorsairDeviceType = descriptor.CorsairDeviceType;
        this.ChannelDeviceType = descriptor.ChannelDeviceType;
        this.CorsairDeviceIndex = descriptor.CorsairDeviceIndex;
        this.DeviceType = descriptor.DeviceType;
        this.DeviceName = deviceName;
        this.Manufacturer = descriptor.Manufacturer;
        this.Model = descriptor.Model;
        this.DeviceId = descriptor.SdkDeviceId;
        this.LedCount = descriptor.LedMapping.Count;
        this.LedOffset = descriptor.LedOffset;
    }

    #endregion
}
