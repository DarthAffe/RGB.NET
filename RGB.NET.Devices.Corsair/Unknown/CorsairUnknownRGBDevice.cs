// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using RGB.NET.Core;

namespace RGB.NET.Devices.Corsair;

/// <inheritdoc cref="CorsairRGBDevice" />
/// <summary>
/// Represents a corsair unknown device.
/// </summary>
public sealed class CorsairUnknownRGBDevice : CorsairRGBDevice, IUnknownDevice
{
    #region Constructors

    internal CorsairUnknownRGBDevice(CorsairDeviceDescriptor descriptor, string deviceName, CorsairUpdateQueue queue)
        : base(descriptor, new CorsairRGBDeviceInfo(descriptor, deviceName), queue)
    { }

    #endregion
}
