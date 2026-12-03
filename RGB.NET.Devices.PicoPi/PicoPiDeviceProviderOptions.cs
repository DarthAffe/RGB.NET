using System;
using RGB.NET.Core;
using RGB.NET.HID;

namespace RGB.NET.Devices.PicoPi;

/// <inheritdoc />
/// <summary>
/// Represents the options of the <see cref="PicoPiDeviceProvider"/>.
/// </summary>
public sealed class PicoPiDeviceProviderOptions : RGBDeviceProviderOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the definitions of the devices the provider looks for.
    /// </summary>
    /// <remarks>
    /// Change them to add a firmware built with other ids. Their provider data is not used.
    /// </remarks>
    /// <example>
    /// <code>
    /// options.DeviceDefinitions = PicoPiDeviceDefinitions.Default.With([new(0x1234, 0x5678, RGBDeviceType.LedStripe, "My Controller", null)]);
    /// </code>
    /// </example>
    public HidDeviceDefinitions<object?> DeviceDefinitions { get; set; } = PicoPiDeviceDefinitions.Default;

    /// <summary>
    /// Gets or sets the interface the colors are sent through. (default <see cref="PicoPi.UpdateMode.Auto"/>)
    /// </summary>
    /// <remarks>
    /// Auto uses the bulk-interface if it can be opened. It carries much more than HID.
    /// </remarks>
    public UpdateMode UpdateMode { get; set; } = UpdateMode.Auto;

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void Validate()
    {
        base.Validate();

        if (DeviceDefinitions == null) throw new ArgumentException($"Invalid provider options: {nameof(DeviceDefinitions)} cannot be null.");
        if (!Enum.IsDefined(UpdateMode)) throw new ArgumentException($"Invalid provider options: the update mode '{UpdateMode}' is unknown.");
    }

    #endregion
}
