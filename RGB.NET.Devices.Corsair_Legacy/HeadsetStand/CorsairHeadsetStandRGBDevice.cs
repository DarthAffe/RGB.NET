// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using RGB.NET.Core;

namespace RGB.NET.Devices.CorsairLegacy;

/// <inheritdoc cref="CorsairRGBDevice" />
/// <summary>
/// Represents a corsair headset stand.
/// </summary>
public sealed class CorsairHeadsetStandRGBDevice : CorsairRGBDevice, IHeadsetStand
{
    #region Constructors

    internal CorsairHeadsetStandRGBDevice(CorsairDeviceDescriptor descriptor, string deviceName, CorsairUpdateQueue queue)
        : base(descriptor, new CorsairRGBDeviceInfo(descriptor, deviceName), queue)
    { }

    #endregion
}
