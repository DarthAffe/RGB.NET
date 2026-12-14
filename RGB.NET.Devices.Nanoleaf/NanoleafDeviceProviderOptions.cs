using System;
using System.Collections.Generic;
using System.Threading;
using RGB.NET.Core;

namespace RGB.NET.Devices.Nanoleaf;

/// <inheritdoc />
/// <summary>
/// Represents the options of the <see cref="NanoleafDeviceProvider"/>.
/// </summary>
public sealed class NanoleafDeviceProviderOptions : RGBDeviceProviderOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the devices the provider loads.
    /// </summary>
    /// <remarks>
    /// Nanoleaf-devices are not discovered, every device needs a definition with its auth token.
    /// The devices are checked every <see cref="DeviceWatchOptions.PollInterval"/>, so devices that are switched off or on are found again.
    /// </remarks>
    public List<NanoleafDeviceDefinition> DeviceDefinitions { get; set; } = [];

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
        NanoleafDeviceProviderOptions clone = (NanoleafDeviceProviderOptions)base.Clone();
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

        foreach (NanoleafDeviceDefinition definition in DeviceDefinitions)
        {
            if (definition == null)
                problems.Add(new OptionsProblem(null, nameof(DeviceDefinitions), $"{nameof(DeviceDefinitions)} cannot contain null."));
            else if (!NanoleafAPI.TryGetBaseAddress(definition.Address, out _))
                problems.Add(new OptionsProblem(definition, nameof(NanoleafDeviceDefinition.Address), $"'{definition.Address}' is not a host name or IPv4 address with an optional port."));
            else if (string.IsNullOrWhiteSpace(definition.AuthToken))
                problems.Add(new OptionsProblem(definition, nameof(NanoleafDeviceDefinition.AuthToken), $"The device '{definition.Address}' needs an auth token."));
        }
    }

    /// <inheritdoc />
    protected override void RemoveDefinitions(IReadOnlySet<object> definitions) => DeviceDefinitions.RemoveAll(definitions.Contains);

    #endregion
}
