using System.Collections.Generic;
using RGB.NET.Core;
using RGB.NET.HID;

namespace RGB.NET.Devices.PlayStation;

/// <inheritdoc />
/// <summary>
/// Represents the options of the <see cref="PlayStationDeviceProvider"/>.
/// </summary>
public sealed class PlayStationDeviceProviderOptions : RGBDeviceProviderOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the definitions of the controllers the provider looks for.
    /// </summary>
    /// <remarks>
    /// Change them to add a controller with other ids that speaks the protocol of the given controller type.
    /// </remarks>
    /// <example>
    /// <code>
    /// options.DeviceDefinitions = PlayStationDeviceDefinitions.Default.With([new(0x054C, 0x1234, RGBDeviceType.GameController, "My Controller", PlayStationControllerType.DualSense)]);
    /// </code>
    /// </example>
    public HidDeviceDefinitions<PlayStationControllerType> DeviceDefinitions { get; set; } = PlayStationDeviceDefinitions.Default;

    /// <summary>
    /// Gets or sets a bool indicating whether controllers connected by bluetooth are loaded.
    /// </summary>
    /// <remarks>
    /// Writing the lighting over bluetooth switches a controller to its full input reports until it is turned off.
    /// Games and other applications reading it through DirectInput might not get usable inputs until then, set it to <c>false</c> to prevent that.
    /// Controllers connected by USB are not affected.
    /// </remarks>
    public bool IsBluetoothEnabled { get; set; } = true;

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void AddProblems(ICollection<OptionsProblem> problems)
    {
        base.AddProblems(problems);

        if (DeviceDefinitions == null) problems.Add(new OptionsProblem(null, nameof(DeviceDefinitions), $"{nameof(DeviceDefinitions)} cannot be null."));
    }

    #endregion
}
