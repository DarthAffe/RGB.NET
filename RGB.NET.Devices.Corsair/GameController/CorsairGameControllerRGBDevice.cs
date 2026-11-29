// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using RGB.NET.Core;

namespace RGB.NET.Devices.Corsair;

/// <inheritdoc cref="CorsairRGBDevice" />
/// <summary>
/// Represents a corsair game controller.
/// </summary>
public sealed class CorsairGameControllerRGBDevice : CorsairRGBDevice, IGameController
{
    #region Constructors

    internal CorsairGameControllerRGBDevice(CorsairDeviceDescriptor descriptor, string deviceName, CorsairUpdateQueue queue)
        : base(descriptor, new CorsairRGBDeviceInfo(descriptor, deviceName), queue)
    { }

    #endregion
}
