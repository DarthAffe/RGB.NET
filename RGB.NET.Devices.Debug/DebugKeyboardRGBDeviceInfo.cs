using RGB.NET.Core;

namespace RGB.NET.Devices.Debug;

/// <inheritdoc cref="DebugRGBDeviceInfo" />
/// <inheritdoc cref="IKeyboardDeviceInfo" />
/// <summary>
/// Represents device information for a simulated keyboard.
/// </summary>
public sealed class DebugKeyboardRGBDeviceInfo : DebugRGBDeviceInfo, IKeyboardDeviceInfo
{
    #region Properties & Fields

    /// <inheritdoc />
    public KeyboardLayoutType Layout { get; }

    /// <inheritdoc />
    public string? LogicalLayout { get; }

    #endregion

    #region Constructors

    internal DebugKeyboardRGBDeviceInfo(DebugDeviceDescriptor descriptor, string deviceName)
        : base(descriptor, deviceName)
    {
        this.Layout = descriptor.KeyboardLayout;
        this.LogicalLayout = descriptor.LogicalLayout;
    }

    #endregion
}
