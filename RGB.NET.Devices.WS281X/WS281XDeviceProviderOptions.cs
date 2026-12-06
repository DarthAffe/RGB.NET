using System;
using System.Collections.Generic;
using RGB.NET.Core;

namespace RGB.NET.Devices.WS281X;

/// <summary>
/// Represents the options of the <see cref="WS281XDeviceProvider"/>.
/// </summary>
// ReSharper disable once InconsistentNaming
public sealed class WS281XDeviceProviderOptions : RGBDeviceProviderOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the controllers the provider loads.
    /// </summary>
    /// <remarks>
    /// They are not discovered, every controller needs a definition.
    /// Controllers that are not connected are checked when devices are plugged in or out and every <see cref="DeviceWatchOptions.FallbackPollInterval"/>,
    /// so controllers that are plugged in or switched on later are found.
    /// </remarks>
    public List<WS281XDeviceDefinition> DeviceDefinitions { get; set; } = [];

    /// <summary>
    /// Gets or sets the time a serial controller may take to answer after its port was opened.
    /// </summary>
    /// <remarks>
    /// Most Arduinos restart when the port is opened. This includes the time they need to boot.
    /// A device that does not answer within it, or keeps sending something else, is not a controller.
    /// </remarks>
    public TimeSpan ConnectTimeout { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Gets or sets the time a controller may take to answer a request.
    /// </summary>
    /// <remarks>
    /// A controller that does not answer in time counts as gone.
    /// </remarks>
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(2);

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override RGBDeviceProviderOptions Clone()
    {
        WS281XDeviceProviderOptions clone = (WS281XDeviceProviderOptions)base.Clone();
        clone.DeviceDefinitions = DeviceDefinitions == null ? null! : [.. DeviceDefinitions];
        return clone;
    }

    /// <inheritdoc />
    protected override void AddProblems(ICollection<OptionsProblem> problems)
    {
        base.AddProblems(problems);

        AddTimeoutProblem(problems, ConnectTimeout, nameof(ConnectTimeout));
        AddTimeoutProblem(problems, RequestTimeout, nameof(RequestTimeout));

        if (DeviceDefinitions == null)
        {
            problems.Add(new OptionsProblem(null, nameof(DeviceDefinitions), $"{nameof(DeviceDefinitions)} cannot be null."));
            return;
        }

        // The keys of serial ports ignore the case on Windows
        HashSet<string> connections = new(StringComparer.Ordinal);
        foreach (WS281XDeviceDefinition definition in DeviceDefinitions)
        {
            if (definition == null)
                problems.Add(new OptionsProblem(null, nameof(DeviceDefinitions), $"{nameof(DeviceDefinitions)} cannot contain null."));
            else if (definition.GetProblem() is { } problem)
                problems.Add(problem);
            else if (!connections.Add(definition.ConnectionKey))
                problems.Add(new OptionsProblem(definition, nameof(Arduino.ArduinoWS281XDeviceDefinition.Port), $"'{definition.Address}' is used by more than one definition."));
        }
    }

    // The serial port takes its timeouts in milliseconds and a controller that never answers would block its update loop
    private static void AddTimeoutProblem(ICollection<OptionsProblem> problems, TimeSpan timeout, string name)
    {
        if ((timeout <= TimeSpan.Zero) || (timeout.TotalMilliseconds > int.MaxValue)) problems.Add(new OptionsProblem(null, name, $"{name} needs to be positive and finite."));
    }

    /// <inheritdoc />
    protected override void RemoveDefinitions(IReadOnlySet<object> definitions) => DeviceDefinitions.RemoveAll(definitions.Contains);

    #endregion
}
