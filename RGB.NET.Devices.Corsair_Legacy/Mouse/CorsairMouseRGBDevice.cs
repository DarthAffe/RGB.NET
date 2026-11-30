// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using RGB.NET.Core;

namespace RGB.NET.Devices.CorsairLegacy;

/// <inheritdoc cref="CorsairRGBDevice" />
/// <summary>
/// Represents a corsair mouse.
/// </summary>
public sealed class CorsairMouseRGBDevice : CorsairRGBDevice, IMouse
{
    #region Constructors

    internal CorsairMouseRGBDevice(CorsairDeviceDescriptor descriptor, string deviceName, CorsairUpdateQueue queue)
        : base(descriptor, new CorsairMouseRGBDeviceInfo(descriptor, deviceName), queue)
    { }

    #endregion
}
