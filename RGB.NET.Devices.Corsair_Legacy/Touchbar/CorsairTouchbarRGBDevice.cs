// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using RGB.NET.Core;

namespace RGB.NET.Devices.CorsairLegacy;

/// <inheritdoc cref="CorsairRGBDevice" />
/// <summary>
/// Represents a corsair touchbar.
/// </summary>
public sealed class CorsairTouchbarRGBDevice : CorsairRGBDevice, IKeypad
{
    #region Constructors

    internal CorsairTouchbarRGBDevice(CorsairDeviceDescriptor descriptor, string deviceName, CorsairUpdateQueue queue)
        : base(descriptor, new CorsairRGBDeviceInfo(descriptor, deviceName), queue)
    { }

    #endregion
}
