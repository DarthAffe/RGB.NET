// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using RGB.NET.Core;

namespace RGB.NET.Devices.Corsair;

/// <inheritdoc cref="CorsairRGBDevice" />
/// <summary>
/// Represents a corsair led strip.
/// </summary>
public sealed class CorsairLedStripRGBDevice : CorsairRGBDevice, ILedStripe
{
    #region Constructors

    internal CorsairLedStripRGBDevice(CorsairDeviceDescriptor descriptor, string deviceName, CorsairUpdateQueue queue)
        : base(descriptor, new CorsairRGBDeviceInfo(descriptor, deviceName), queue)
    { }

    #endregion
}
