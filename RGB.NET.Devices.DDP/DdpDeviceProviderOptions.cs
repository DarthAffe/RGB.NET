using System;
using System.Collections.Generic;
using RGB.NET.Core;

namespace RGB.NET.Devices.DDP;

/// <inheritdoc />
/// <summary>
/// Represents the options of the <see cref="DdpDeviceProvider"/>.
/// </summary>
public sealed class DdpDeviceProviderOptions : RGBDeviceProviderOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the devices the provider loads.
    /// </summary>
    /// <remarks>
    /// DDP-devices are not discovered, every device needs a definition.
    /// The host names are resolved again every <see cref="DeviceWatchOptions.PollInterval"/>, so a receiver whose address changed is found again.
    /// </remarks>
    public List<DdpDeviceDefinition> DeviceDefinitions { get; set; } = [];

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override RGBDeviceProviderOptions Clone()
    {
        DdpDeviceProviderOptions clone = (DdpDeviceProviderOptions)base.Clone();
        clone.DeviceDefinitions = DeviceDefinitions == null ? null! : [.. DeviceDefinitions];
        return clone;
    }

    /// <inheritdoc />
    protected override void Validate()
    {
        base.Validate();

        if (DeviceDefinitions == null) throw new ArgumentException($"Invalid provider options: {nameof(DeviceDefinitions)} cannot be null.");

        // LEDs of a receiver written by two devices would show only one of them
        Dictionary<(string Hostname, int Port), List<(int Start, int End)>> usedLeds = [];
        foreach (DdpDeviceDefinition definition in DeviceDefinitions)
        {
            if (definition == null) throw new ArgumentException($"Invalid provider options: {nameof(DeviceDefinitions)} cannot contain null.");

            definition.Validate();

            (string, int) receiver = (definition.Hostname.ToLowerInvariant(), definition.Port);
            if (!usedLeds.TryGetValue(receiver, out List<(int Start, int End)>? used))
                usedLeds.Add(receiver, used = []);

            int start = definition.Offset;
            int end = definition.Offset + definition.LedCount;
            if (used.Exists(x => (start < x.End) && (x.Start < end)))
                throw new ArgumentException($"Invalid provider options: The device '{definition.Model}' uses LEDs of the receiver '{definition.Hostname}:{definition.Port}' that another device uses already.");

            used.Add((start, end));
        }
    }

    #endregion
}
