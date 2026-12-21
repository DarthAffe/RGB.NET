using RGB.NET.Core;

namespace RGB.NET.Devices.Asus;

/// <inheritdoc cref="AsusRGBDeviceInfo" />
/// <inheritdoc cref="IKeyboardDeviceInfo" />
/// <summary>
/// Represents the device information of an Asus keyboard.
/// </summary>
public sealed class AsusKeyboardRGBDeviceInfo : AsusRGBDeviceInfo, IKeyboardDeviceInfo
{
    #region Properties & Fields

    /// <inheritdoc />
    public KeyboardLayoutType Layout => KeyboardLayoutType.Unknown;

    /// <inheritdoc />
    public string? LogicalLayout => null;

    #endregion

    #region Constructors

    /// <inheritdoc />
    /// <summary>
    /// Internal constructor of managed <see cref="AsusKeyboardRGBDeviceInfo" />.
    /// </summary>
    /// <param name="descriptor">The description of the keyboard.</param>
    /// <param name="deviceName">The unique name of the keyboard.</param>
    internal AsusKeyboardRGBDeviceInfo(AsusDeviceDescriptor descriptor, string deviceName)
        : base(descriptor, deviceName)
    { }

    #endregion
}
