using System;
using System.Collections.Generic;
using System.Threading;
using RGB.NET.Core;

namespace RGB.NET.Devices.WLED;

/// <inheritdoc />
/// <summary>
/// Represents the options of the <see cref="WledDeviceProvider"/>.
/// </summary>
public sealed class WledDeviceProviderOptions : RGBDeviceProviderOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the devices the provider loads.
    /// </summary>
    /// <remarks>
    /// WLED-devices are not discovered, every device needs a definition.
    /// The devices are checked every <see cref="DeviceWatchOptions.PollInterval"/>, so devices that are switched off or on are found again.
    /// </remarks>
    public List<WledDeviceDefinition> DeviceDefinitions { get; set; } = [];

    /// <summary>
    /// Gets or sets the time a device may take to answer a request.
    /// </summary>
    /// <remarks>
    /// A device that does not answer in time counts as unreachable.
    /// </remarks>
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(2);

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override RGBDeviceProviderOptions Clone()
    {
        WledDeviceProviderOptions clone = (WledDeviceProviderOptions)base.Clone();
        clone.DeviceDefinitions = DeviceDefinitions == null ? null! : [.. DeviceDefinitions];
        return clone;
    }

    /// <inheritdoc />
    protected override void AddProblems(ICollection<OptionsProblem> problems)
    {
        base.AddProblems(problems);

        if ((RequestTimeout <= TimeSpan.Zero) && (RequestTimeout != Timeout.InfiniteTimeSpan)) problems.Add(new OptionsProblem(null, nameof(RequestTimeout), $"{nameof(RequestTimeout)} needs to be positive or infinite."));

        if (DeviceDefinitions == null)
        {
            problems.Add(new OptionsProblem(null, nameof(DeviceDefinitions), $"{nameof(DeviceDefinitions)} cannot be null."));
            return;
        }

        foreach (WledDeviceDefinition definition in DeviceDefinitions)
        {
            if (definition == null)
                problems.Add(new OptionsProblem(null, nameof(DeviceDefinitions), $"{nameof(DeviceDefinitions)} cannot contain null."));
            else if (!WledAPI.TryGetBaseAddress(definition.Address, out _))
                problems.Add(new OptionsProblem(definition, nameof(WledDeviceDefinition.Address), $"'{definition.Address}' is not a host name or IP address with an optional port."));
        }
    }

    /// <inheritdoc />
    protected override void RemoveDefinitions(IReadOnlySet<object> definitions) => DeviceDefinitions.RemoveAll(definitions.Contains);

    #endregion
}
