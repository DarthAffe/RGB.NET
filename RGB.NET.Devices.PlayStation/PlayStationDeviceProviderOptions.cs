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
