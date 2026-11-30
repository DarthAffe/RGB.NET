// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using RGB.NET.Core;

namespace RGB.NET.Devices.CorsairLegacy;

/// <inheritdoc cref="CorsairRGBDevice" />
/// <summary>
/// Represents a corsair mainboard.
/// </summary>
public sealed class CorsairMainboardRGBDevice : CorsairRGBDevice, IMainboard
{
    #region Constructors

    internal CorsairMainboardRGBDevice(CorsairDeviceDescriptor descriptor, string deviceName, CorsairUpdateQueue queue)
        : base(descriptor, new CorsairRGBDeviceInfo(descriptor, deviceName), queue)
    { }

    #endregion
}
