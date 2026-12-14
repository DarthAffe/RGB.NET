namespace RGB.NET.Layout;

/// <summary>
/// Represents the options used to apply a <see cref="DeviceLayout"/> to a device.
/// </summary>
public sealed class LayoutApplyOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets a bool indicating whether LEDs that are in the layout but not on the device are created.
    /// </summary>
    public bool CreateMissingLeds { get; set; }

    /// <summary>
    /// Gets or sets a bool indicating whether LEDs that are on the device but not in the layout are removed.
    /// </summary>
    public bool RemoveExcessLeds { get; set; }

    #endregion
}
