// ReSharper disable UnusedMember.Global

using System.Collections.Generic;
using System.Linq;

namespace RGB.NET.Core;

/// <summary>
/// Offers some extensions and helper-methods for the work with the surface.
/// </summary>
public static class SurfaceExtensions
{
    #region Methods

    /// <summary>
    /// Gets all devices of a specific type.
    /// </summary>
    /// <typeparam name="T">The type of devices to get.</typeparam>
    /// <param name="surface">The surface to get the devices from.</param>
    /// <returns>A collection of devices with the specified type.</returns>
    public static IEnumerable<T> GetDevices<T>(this RGBSurface surface)
        where T : IRGBDevice
        => surface.Devices.OfType<T>();

    /// <summary>
    /// Gets all devices of the specified <see cref="RGBDeviceType"/>.
    /// </summary>
    /// <param name="surface">The surface to get the devices from.</param>
    /// <param name="deviceType">The <see cref="RGBDeviceType"/> of the devices to get. Several types can be combined.</param>
    /// <returns>A collection of devices matching the specified <see cref="RGBDeviceType"/>.</returns>
    public static IEnumerable<IRGBDevice> GetDevices(this RGBSurface surface, RGBDeviceType deviceType)
        => surface.Devices.Where(d => deviceType.HasFlag(d.DeviceInfo.DeviceType));

    /// <summary>
    /// Gets the attached device with the specified id.
    /// </summary>
    /// <param name="surface">The surface to get the device from.</param>
    /// <param name="id">The id of the device.</param>
    /// <returns>The device or <c>null</c> if no attached device has this id.</returns>
    public static IRGBDevice? FindDevice(this RGBSurface surface, DeviceId id)
    {
        foreach (IRGBDevice device in surface.Devices)
            if (device.Id == id)
                return device;

        return null;
    }

    /// <summary>
    /// Places all devices next to each other in one row, so they don't overlap.
    /// </summary>
    /// <param name="surface">The surface containing the devices.</param>
    /// <param name="spacing">The space between two devices.</param>
    public static void AlignDevices(this RGBSurface surface, float spacing = 1)
    {
        float x = 0;
        foreach (IRGBDevice device in surface.Devices)
        {
            // rotated devices don't start at their location, so their boundary is aligned instead
            Rectangle boundary = device.Boundary;
            device.Location = new Point(x - (boundary.Location.X - device.Location.X), device.Location.Y - boundary.Location.Y);
            x += boundary.Size.Width + spacing;
        }
    }

    #endregion
}
