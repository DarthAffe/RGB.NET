// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;

namespace RGB.NET.Devices.WS281X.NodeMCU;

// ReSharper disable once InconsistentNaming
/// <inheritdoc />
/// <summary>
/// Represents the configuration of a NodeMCU (ESP8266) running the 'RGB.NET_NodeMCU' sketch.
/// </summary>
/// <remarks>
/// Every channel with at least one LED is loaded as a device. The channels and their LEDs are read from the controller.
/// </remarks>
/// <param name="hostname">The host name or IP address of the controller, optionally with the port of its web server, for example "ledcontroller.local" or "192.168.0.42".</param>
/// <param name="updateMode">The way the colors are sent to the controller.</param>
public sealed class NodeMCUWS281XDeviceDefinition(string hostname, NodeMCUUpdateMode updateMode = NodeMCUUpdateMode.Udp) : WS281XDeviceDefinition
{
    #region Properties & Fields

    /// <summary>
    /// Gets the host name or IP address of the controller, optionally with the port of its web server.
    /// </summary>
    public string Hostname { get; } = hostname;

    /// <summary>
    /// Gets the way the colors are sent to the controller.
    /// </summary>
    public NodeMCUUpdateMode UpdateMode { get; } = updateMode;

    /// <summary>
    /// Gets the port the controller receives the colors on if <see cref="UpdateMode"/> is <see cref="NodeMCUUpdateMode.Udp"/>.
    /// </summary>
    public int Port { get; init; } = 1872;

    /// <inheritdoc />
    internal override string Address => Hostname;

    /// <inheritdoc />
    internal override string ConnectionKey => $"address:{Hostname.ToLowerInvariant()}";

    /// <inheritdoc />
    internal override string DefaultManufacturer => "NodeMCU";

    /// <inheritdoc />
    internal override string DefaultModel => "WS2812 WLAN";

    #endregion

    #region Methods

    /// <inheritdoc />
    internal override void Validate()
    {
        if (!TryGetBaseAddress(Hostname, out _)) throw new ArgumentException($"Invalid provider options: '{Hostname}' isn't a host name or IP address with an optional port.");
        if (!Enum.IsDefined(UpdateMode)) throw new ArgumentException($"Invalid provider options: the update mode of the NodeMCU at '{Hostname}' is invalid.");
        if ((Port <= 0) || (Port > ushort.MaxValue)) throw new ArgumentException($"Invalid provider options: the port of the NodeMCU at '{Hostname}' needs to be between 1 and {ushort.MaxValue}.");
    }

    /// <inheritdoc />
    internal override WS281XController CreateController(int index, WS281XControllerContext context)
    {
        TryGetBaseAddress(Hostname, out Uri baseAddress);
        return new NodeMCUController(this, index, context, baseAddress);
    }

    /// <summary>
    /// Gets the base address of the web server of the controller at the specified address.
    /// </summary>
    /// <param name="address">The host name or IP address of the controller, optionally with the port of its web server.</param>
    /// <param name="baseAddress">The base address.</param>
    /// <returns><c>true</c> if the address is a valid host with an optional port; otherwise, <c>false</c>.</returns>
    internal static bool TryGetBaseAddress(string? address, out Uri baseAddress)
    {
        baseAddress = null!;
        if (string.IsNullOrWhiteSpace(address) || address.Contains('/') || address.Contains('?') || address.Contains('#') || address.Contains('@')) return false;
        if (!Uri.TryCreate($"http://{address}/", UriKind.Absolute, out Uri? uri)) return false;

        baseAddress = uri;
        return true;
    }

    #endregion
}
