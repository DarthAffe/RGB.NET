// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using RGB.NET.Core;

namespace RGB.NET.Devices.Corsair;

/// <inheritdoc cref="CorsairRGBDevice" />
/// <summary>
/// Represents a corsair cooler.
/// </summary>
public sealed class CorsairCoolerRGBDevice : CorsairRGBDevice, ICooler
{
    #region Constructors

    internal CorsairCoolerRGBDevice(CorsairDeviceDescriptor descriptor, string deviceName, CorsairUpdateQueue queue)
        : base(descriptor, new CorsairRGBDeviceInfo(descriptor, deviceName), queue)
    { }

    #endregion
}
