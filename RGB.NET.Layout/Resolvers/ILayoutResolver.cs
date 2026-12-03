using RGB.NET.Core;

namespace RGB.NET.Layout;

/// <summary>
/// Represents a source of <see cref="DeviceLayout"/>s for devices.
/// </summary>
public interface ILayoutResolver
{
    /// <summary>
    /// Gets the layout of the specified device.
    /// </summary>
    /// <param name="device">The device to get the layout for.</param>
    /// <returns>The layout or <c>null</c> if there is none for this device.</returns>
    DeviceLayout? Resolve(IRGBDevice device);
}
