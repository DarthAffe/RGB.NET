using System;
using System.Collections.Generic;
using System.Threading;
using RGB.NET.Core;

namespace RGB.NET.Devices.OpenRGB;

/// <inheritdoc />
/// <summary>
/// Represents the options of the <see cref="OpenRGBDeviceProvider"/>.
/// </summary>
/// <remarks>
/// A provider connects to one OpenRGB server. Use a provider per server to load the devices of several.
/// </remarks>
public sealed class OpenRGBDeviceProviderOptions : RGBDeviceProviderOptions
{
    #region Constants

    /// <summary>
    /// The default port of the OpenRGB SDK server.
    /// </summary>
    public const int DEFAULT_PORT = 6742;

    internal const string DEFAULT_NAME = "OpenRGB";

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets or sets the name of the provider.
    /// </summary>
    /// <remarks>
    /// It is the provider part of the ids of the devices.
    /// Give every provider its own name if several servers are used, so the devices of different servers cannot get the same id.
    /// </remarks>
    public string Name { get; set; } = DEFAULT_NAME;

    /// <summary>
    /// Gets or sets the host name or IP address of the server.
    /// </summary>
    public string Host { get; set; } = "127.0.0.1";

    /// <summary>
    /// Gets or sets the port of the server.
    /// </summary>
    public int Port { get; set; } = DEFAULT_PORT;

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
    /// A server that does not answer in time is treated as lost.
    /// </remarks>
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(2);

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
    protected override void AddProblems(ICollection<OptionsProblem> problems)
    {
        base.AddProblems(problems);

        if (string.IsNullOrWhiteSpace(Host)) problems.Add(new OptionsProblem(null, nameof(Host), $"{nameof(Host)} cannot be empty."));
        if ((Port <= 0) || (Port > ushort.MaxValue)) problems.Add(new OptionsProblem(null, nameof(Port), $"{nameof(Port)} needs to be between 1 and {ushort.MaxValue}."));
        if (ClientName == null) problems.Add(new OptionsProblem(null, nameof(ClientName), $"{nameof(ClientName)} cannot be null."));
        if ((ConnectTimeout <= TimeSpan.Zero) && (ConnectTimeout != Timeout.InfiniteTimeSpan)) problems.Add(new OptionsProblem(null, nameof(ConnectTimeout), $"{nameof(ConnectTimeout)} needs to be positive or infinite."));
        if ((RequestTimeout <= TimeSpan.Zero) && (RequestTimeout != Timeout.InfiniteTimeSpan)) problems.Add(new OptionsProblem(null, nameof(RequestTimeout), $"{nameof(RequestTimeout)} needs to be positive or infinite."));
    }

    #endregion
}
