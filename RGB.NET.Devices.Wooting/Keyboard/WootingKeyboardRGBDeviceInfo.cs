using RGB.NET.Core;

namespace RGB.NET.Devices.Wooting;

/// <inheritdoc cref="WootingRGBDeviceInfo" />
/// <inheritdoc cref="IKeyboardDeviceInfo" />
/// <summary>
/// Represents the device information of a Wooting keyboard.
/// </summary>
public sealed class WootingKeyboardRGBDeviceInfo : WootingRGBDeviceInfo, IKeyboardDeviceInfo
{
    #region Properties & Fields

    /// <inheritdoc />
    public KeyboardLayoutType Layout { get; }

    /// <summary>
    /// Gets the <see cref="WootingLayoutType"/> of the keyboard.
    /// </summary>
    public WootingLayoutType PhysicalLayout { get; }

    /// <inheritdoc />
    public string? LogicalLayout => null;

    #endregion

    #region Constructors

    /// <summary>
    /// Internal constructor of managed <see cref="WootingKeyboardRGBDeviceInfo" />.
    /// </summary>
    /// <param name="descriptor">The description of the keyboard.</param>
    /// <param name="deviceName">The unique name of the keyboard.</param>
    internal WootingKeyboardRGBDeviceInfo(WootingDeviceDescriptor descriptor, string deviceName)
        : base(descriptor, deviceName)
    {
        this.PhysicalLayout = descriptor.PhysicalLayout;
        this.Layout = GetLayoutType(PhysicalLayout);
    }

    #endregion

    #region Methods

    internal static KeyboardLayoutType GetLayoutType(WootingLayoutType layout)
        => layout switch
        {
            WootingLayoutType.ANSI => KeyboardLayoutType.ANSI,
            WootingLayoutType.ISO => KeyboardLayoutType.ISO,
            WootingLayoutType.JIS => KeyboardLayoutType.JIS,
            WootingLayoutType.ANSI_SPLIT_SPACEBAR => KeyboardLayoutType.ANSI,
            WootingLayoutType.ISO_SPLIT_SPACEBAR => KeyboardLayoutType.ISO,
            _ => KeyboardLayoutType.Unknown
        };

    #endregion
}
