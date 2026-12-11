using System.Collections.Generic;
using System.Linq;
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
    /// DDP-devices are not discovered, every device needs a definition. A definition listed more than once is loaded once.
    /// The host names are resolved again every <see cref="DeviceWatchOptions.PollInterval"/>, so a receiver whose address changed is found again.
    /// </remarks>
    public List<DdpDeviceDefinition> DeviceDefinitions { get; set; } = [];

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override RGBDeviceProviderOptions Clone()
    {
        DdpDeviceProviderOptions clone = (DdpDeviceProviderOptions)base.Clone();
        clone.DeviceDefinitions = DeviceDefinitions == null ? null! : [.. DeviceDefinitions.Distinct<DdpDeviceDefinition>(ReferenceEqualityComparer.Instance)];
        return clone;
    }

    /// <inheritdoc />
    protected override void AddProblems(ICollection<OptionsProblem> problems)
    {
        base.AddProblems(problems);

        if (DeviceDefinitions == null)
        {
            problems.Add(new OptionsProblem(null, nameof(DeviceDefinitions), $"{nameof(DeviceDefinitions)} cannot be null."));
            return;
        }

        // LEDs of a receiver written by two devices would show only one of them
        Dictionary<(string Hostname, int Port), List<(int Start, int End)>> usedLeds = [];
        HashSet<object> listed = new(ReferenceEqualityComparer.Instance);
        foreach (DdpDeviceDefinition definition in DeviceDefinitions)
        {
            if (definition == null)
            {
                problems.Add(new OptionsProblem(null, nameof(DeviceDefinitions), $"{nameof(DeviceDefinitions)} cannot contain null."));
                continue;
            }

            // Listed twice it is still one device, the copy of the provider has it once
            if (!listed.Add(definition)) continue;

            if (definition.GetProblem() is { } problem)
            {
                problems.Add(problem);
                continue;
            }

            (string, int) receiver = (definition.Hostname.ToLowerInvariant(), definition.Port);
            if (!usedLeds.TryGetValue(receiver, out List<(int Start, int End)>? used))
                usedLeds.Add(receiver, used = []);

            int start = definition.Offset;
            int end = definition.Offset + definition.LedCount;
            if (used.Exists(x => (start < x.End) && (x.Start < end)))
                problems.Add(new OptionsProblem(definition, nameof(DdpDeviceDefinition.Offset), $"The device '{definition.Model}' uses LEDs of the receiver '{definition.Hostname}:{definition.Port}' that another device uses already."));
            else
                used.Add((start, end));
        }
    }

    /// <inheritdoc />
    protected override void RemoveDefinitions(IReadOnlySet<object> definitions) => DeviceDefinitions.RemoveAll(definitions.Contains);

    #endregion
}
