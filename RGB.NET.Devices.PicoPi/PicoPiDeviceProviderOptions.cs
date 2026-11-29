using System;
using RGB.NET.Core;
using RGB.NET.HID;

namespace RGB.NET.Devices.PicoPi;

/// <summary>
/// Represents the options of the <see cref="PicoPiDeviceProvider"/>.
/// </summary>
public sealed class PicoPiDeviceProviderOptions : RGBDeviceProviderOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the definitions of the devices the provider looks for, for example to add a firmware built with other ids.
    /// </summary>
    /// <example>
    /// <code>
    /// options.DeviceDefinitions = PicoPiDeviceDefinitions.Default.With([new(0x1234, 0x5678, RGBDeviceType.LedStripe, "My Controller", new(LedMappings.StripeMapping))]);
    /// </code>
    /// </example>
    public HidDeviceDefinitions<PicoPiDeviceData> DeviceDefinitions { get; set; } = PicoPiDeviceDefinitions.Default;

    /// <summary>
    /// Gets or sets the endpoint used to update devices. (default <see cref="PicoPi.UpdateMode.Auto"/>).
    /// If auto is set it automatically is using bulk-updates for devices with more than 40 LEDs if supported. Else HID is used.
    /// </summary>
    public UpdateMode UpdateMode { get; set; } = UpdateMode.Auto;

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void Validate()
    {
        base.Validate();

        if (DeviceDefinitions == null) throw new ArgumentException($"Invalid provider options: {nameof(DeviceDefinitions)} can't be null.");
        if (!Enum.IsDefined(UpdateMode)) throw new ArgumentException($"Invalid provider options: the update mode '{UpdateMode}' is unknown.");

        foreach (HidDeviceDefinition<PicoPiDeviceData> definition in DeviceDefinitions)
            if (definition.ProviderData?.LedMapping == null)
                throw new ArgumentException($"Invalid provider options: the device {definition.VendorId:X4}:{definition.ProductId:X4} has no led mapping.");
    }

    #endregion
}
