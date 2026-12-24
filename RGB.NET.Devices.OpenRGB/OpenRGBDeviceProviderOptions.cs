using System;
using System.Collections.Generic;
using System.Threading;
using RGB.NET.Core;

namespace RGB.NET.Devices.OpenRGB;

/// <inheritdoc />
/// <summary>
/// Represents the options of the <see cref="OpenRGBDeviceProvider"/>.
/// </summary>
public sealed class OpenRGBDeviceProviderOptions : RGBDeviceProviderOptions
{
    #region Constants

    /// <summary>
    /// The default port of the OpenRGB SDK server.
    /// </summary>
    public const int DEFAULT_PORT = 6742;

    internal const string DEFAULT_NAME = "OpenRGB";
    internal const string DEFAULT_HOST = "127.0.0.1";

    #endregion

    #region Properties & Fields

    private bool _hasSkippedServers;

    /// <summary>
    /// Gets or sets the name of the provider.
    /// </summary>
    /// <remarks>
    /// It is the provider part of the ids of the devices.
    /// </remarks>
    public string Name { get; set; } = DEFAULT_NAME;

    /// <summary>
    /// Gets or sets the servers the provider connects to.
    /// </summary>
    /// <remarks>
    /// If empty the provider connects to the local server at 127.0.0.1:6742.
    /// Every server is connected on its own. A server that is lost only disconnects its own devices and is connected again as set by <see cref="RGBDeviceProviderOptions.SessionRetry"/>.
    /// The session of the provider is lost once no server is connected anymore.
    /// </remarks>
    public List<OpenRGBServerDefinition> Servers { get; set; } = [];

    /// <summary>
    /// Gets or sets the name the provider is shown with in OpenRGB.
    /// </summary>
    public string ClientName { get; set; } = "RGB.NET";

    /// <summary>
    /// Gets or sets the time the server may take to accept the connection.
    /// </summary>
    /// <remarks>
    /// A server that does not accept it in time is unavailable, the same as one that refuses it.
    /// </remarks>
    public TimeSpan ConnectTimeout { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Gets or sets the time the server may take to answer a request.
    /// </summary>
    /// <remarks>
    /// A server that does not answer in time is treated as lost. If only the data of a device is missing, the device list is read again once, since the device might be gone.
    /// </remarks>
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Gets or sets the time after which the colors of a device are sent again even if they did not change.
    /// </summary>
    /// <remarks>
    /// This restores devices that lost their colors, like after a wake, and finds a lost connection while nothing is drawn.
    /// <see cref="Timeout.InfiniteTimeSpan"/> sends only changes.
    /// </remarks>
    public TimeSpan HeartbeatInterval { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Gets or sets a bool indicating whether devices without a 'Direct' mode are loaded as well.
    /// </summary>
    /// <remarks>
    /// They might not show the colors set.
    /// </remarks>
    public bool IncludeDevicesWithoutDirectMode { get; set; }

    /// <summary>
    /// Gets or sets the device types that are split into a device per zone.
    /// </summary>
    /// <remarks>
    /// Devices with segments are always split.
    /// </remarks>
    public RGBDeviceType PerZoneDeviceTypes { get; set; } = RGBDeviceType.LedStripe | RGBDeviceType.Mainboard | RGBDeviceType.Speaker;

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override RGBDeviceProviderOptions Clone()
    {
        OpenRGBDeviceProviderOptions clone = (OpenRGBDeviceProviderOptions)base.Clone();
        clone.Servers = Servers == null ? null! : [.. Servers];
        return clone;
    }

    /// <inheritdoc />
    protected override void AddProblems(ICollection<OptionsProblem> problems)
    {
        base.AddProblems(problems);

        if (ClientName == null) problems.Add(new OptionsProblem(null, nameof(ClientName), $"{nameof(ClientName)} cannot be null."));
        if ((ConnectTimeout <= TimeSpan.Zero) && (ConnectTimeout != Timeout.InfiniteTimeSpan)) problems.Add(new OptionsProblem(null, nameof(ConnectTimeout), $"{nameof(ConnectTimeout)} needs to be positive or infinite."));
        if ((RequestTimeout <= TimeSpan.Zero) && (RequestTimeout != Timeout.InfiniteTimeSpan)) problems.Add(new OptionsProblem(null, nameof(RequestTimeout), $"{nameof(RequestTimeout)} needs to be positive or infinite."));
        if ((HeartbeatInterval <= TimeSpan.Zero) && (HeartbeatInterval != Timeout.InfiniteTimeSpan)) problems.Add(new OptionsProblem(null, nameof(HeartbeatInterval), $"{nameof(HeartbeatInterval)} needs to be positive or infinite."));

        if (Servers == null)
        {
            problems.Add(new OptionsProblem(null, nameof(Servers), $"{nameof(Servers)} cannot be null."));
            return;
        }

        // The key is part of the ids, two servers with the same one would mix up their devices
        HashSet<string> keys = new(StringComparer.Ordinal);
        foreach (OpenRGBServerDefinition server in Servers)
        {
            if (server == null)
                problems.Add(new OptionsProblem(null, nameof(Servers), $"{nameof(Servers)} cannot contain null."));
            else if (server.GetProblem() is { } problem)
                problems.Add(problem);
            else if (!keys.Add(server.Key))
                problems.Add(new OptionsProblem(server, nameof(OpenRGBServerDefinition.Key), $"The {nameof(OpenRGBServerDefinition.Key)} '{server.Key}' of the server at '{server.Host}' is already used by another server."));
        }
    }

    /// <inheritdoc />
    protected override void RemoveDefinitions(IReadOnlySet<object> definitions)
    {
        if (Servers.RemoveAll(definitions.Contains) > 0)
            _hasSkippedServers = true;
    }

    /// <summary>
    /// Gets the servers to connect to.
    /// </summary>
    /// <remarks>
    /// The local server if none is set. If all set servers were skipped, there is none.
    /// </remarks>
    /// <returns>The servers.</returns>
    internal IReadOnlyList<OpenRGBServerDefinition> GetServers()
        => (Servers.Count > 0) || _hasSkippedServers ? Servers : [new OpenRGBServerDefinition(DEFAULT_HOST)];

    #endregion
}
