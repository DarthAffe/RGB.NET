// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using RGB.NET.Core;

namespace RGB.NET.Devices.Corsair;

/// <inheritdoc cref="CorsairRGBDevice" />
/// <summary>
/// Represents a corsair memory module.
/// </summary>
public sealed class CorsairMemoryRGBDevice : CorsairRGBDevice, IDRAM
{
    #region Constructors

    internal CorsairMemoryRGBDevice(CorsairDeviceDescriptor descriptor, string deviceName, CorsairUpdateQueue queue)
        : base(descriptor, new CorsairRGBDeviceInfo(descriptor, deviceName), queue)
    { }

    #endregion
}
