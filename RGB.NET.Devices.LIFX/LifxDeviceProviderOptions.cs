using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using RGB.NET.Core;

namespace RGB.NET.Devices.LIFX;

/// <inheritdoc />
/// <summary>
/// Represents the options of the <see cref="LifxDeviceProvider"/>.
/// </summary>
public sealed class LifxDeviceProviderOptions : RGBDeviceProviderOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the devices the provider loads.
    /// </summary>
    /// <remarks>
    /// The devices are checked every <see cref="DeviceWatchOptions.PollInterval"/>, so devices that are switched off or on are found again.
    /// Devices that are not configured are only loaded if <see cref="Discovery"/> is enabled.
    /// </remarks>
    public List<LifxDeviceDefinition> DeviceDefinitions { get; set; } = [];

    /// <summary>
    /// Gets or sets the options for searching devices in the network.
    /// </summary>
    /// <remarks>
    /// The search is disabled by default.
    /// </remarks>
    public LifxDiscoveryOptions Discovery { get; set; } = new();

    /// <summary>
    /// Gets or sets the time a device may take to answer a request.
    /// </summary>
    /// <remarks>
    /// A device that does not answer in time counts as unreachable. The search collects answers for this time.
    /// A device that is new to the provider is asked for the requests it supports and needs the whole time for the ones it does not.
    /// </remarks>
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(1);

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override RGBDeviceProviderOptions Clone()
    {
        LifxDeviceProviderOptions clone = (LifxDeviceProviderOptions)base.Clone();
        clone.DeviceDefinitions = DeviceDefinitions == null ? null! : [.. DeviceDefinitions];
        clone.Discovery = Discovery?.Clone()!;
        return clone;
    }

    /// <inheritdoc />
    protected override void AddProblems(ICollection<OptionsProblem> problems)
    {
        base.AddProblems(problems);

        if (RequestTimeout <= TimeSpan.Zero) problems.Add(Invalid(nameof(RequestTimeout), $"{nameof(RequestTimeout)} needs to be positive."));

        if (Discovery == null) problems.Add(Invalid(nameof(Discovery), $"{nameof(Discovery)} cannot be null."));
        else
        {
            if (!IPAddress.TryParse(Discovery.Address, out IPAddress? address) || (address.AddressFamily != AddressFamily.InterNetwork))
                problems.Add(Invalid($"{nameof(Discovery)}.{nameof(LifxDiscoveryOptions.Address)}", $"{nameof(Discovery)}.{nameof(LifxDiscoveryOptions.Address)} '{Discovery.Address}' is not an IPv4 address."));
            if ((Discovery.Port <= 0) || (Discovery.Port > ushort.MaxValue))
                problems.Add(Invalid($"{nameof(Discovery)}.{nameof(LifxDiscoveryOptions.Port)}", $"{nameof(Discovery)}.{nameof(LifxDiscoveryOptions.Port)} {Discovery.Port} is invalid."));
        }

        if (DeviceDefinitions == null)
        {
            problems.Add(Invalid(nameof(DeviceDefinitions), $"{nameof(DeviceDefinitions)} cannot be null."));
            return;
        }

        foreach (LifxDeviceDefinition definition in DeviceDefinitions)
        {
            if (definition == null)
                problems.Add(Invalid(nameof(DeviceDefinitions), $"{nameof(DeviceDefinitions)} cannot contain null."));
            else if (!LifxAddress.TryParse(definition.Address, out _, out _))
                problems.Add(new OptionsProblem(definition, nameof(LifxDeviceDefinition.Address), $"'{definition.Address}' is not a host name or IPv4 address with an optional port."));
        }
    }

    private static OptionsProblem Invalid(string property, string message) => new(null, property, message);

    /// <inheritdoc />
    protected override void RemoveDefinitions(IReadOnlySet<object> definitions) => DeviceDefinitions.RemoveAll(definitions.Contains);

    #endregion
}
