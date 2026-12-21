using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Layout;

namespace RGB.NET.Devices.Debug;

/// <inheritdoc />
/// <summary>
/// Represents a simulated device built from a layout.
/// </summary>
public sealed class DebugRGBDevice : RGBDevice<DebugRGBDeviceInfo, LedId>
{
    #region Properties & Fields

    /// <summary>
    /// Gets the layout this device is built from.
    /// </summary>
    public DeviceLayout Layout { get; }

    #endregion

    #region Constructors

    internal DebugRGBDevice(DebugDeviceDescriptor descriptor, string deviceName, DebugDeviceUpdateQueue queue)
        : base(descriptor.Id, descriptor.IsKeyboard ? new DebugKeyboardRGBDeviceInfo(descriptor, deviceName) : new DebugRGBDeviceInfo(descriptor, deviceName), queue)
    {
        this.Layout = descriptor.Layout;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void InitializeLeds(LedCollection.Builder leds) => Layout.ApplyTo(leds, new LayoutApplyOptions { CreateMissingLeds = true });

    /// <inheritdoc />
    protected override bool TryResolveKey(LedId id, out LedId key)
    {
        key = id;
        return true;
    }

    #endregion
}
