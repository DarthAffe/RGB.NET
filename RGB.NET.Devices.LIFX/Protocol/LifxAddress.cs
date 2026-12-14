using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace RGB.NET.Devices.LIFX;

/// <summary>
/// Contains the parsing and resolving of the addresses of LIFX-devices.
/// </summary>
/// <remarks>
/// LIFX-devices are only reachable over IPv4.
/// </remarks>
internal static class LifxAddress
{
    #region Methods

    /// <summary>
    /// Splits the specified address into host and port.
    /// </summary>
    /// <param name="address">The host name or IPv4 address of the device, optionally with its port.</param>
    /// <param name="host">The host name or IPv4 address.</param>
    /// <param name="port">The port, <see cref="LifxPacket.DEFAULT_PORT"/> if none is specified.</param>
    /// <returns><c>true</c> if the address is a valid host name or IPv4 address with an optional port; otherwise, <c>false</c>.</returns>
    internal static bool TryParse(string? address, out string host, out int port)
    {
        host = null!;
        port = 0;
        if (string.IsNullOrWhiteSpace(address) || address.Contains('/') || address.Contains('?') || address.Contains('#') || address.Contains('@')) return false;

        // The scheme has no default port, so a missing port is -1
        if (!Uri.TryCreate($"lifx://{address}/", UriKind.Absolute, out Uri? uri)) return false;
        if (uri.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4)) return false;
        if (uri.Port == 0) return false;

        host = uri.DnsSafeHost;
        port = uri.Port < 0 ? LifxPacket.DEFAULT_PORT : uri.Port;
        return true;
    }

    /// <summary>
    /// Resolves the IPv4 endpoint of the specified host.
    /// </summary>
    /// <param name="host">The host name or IPv4 address.</param>
    /// <param name="port">The port.</param>
    /// <param name="cancellationToken">The token to cancel the lookup.</param>
    /// <returns>The endpoint.</returns>
    /// <exception cref="SocketException">The host name does not resolve to an IPv4 address.</exception>
    internal static async Task<IPEndPoint> ResolveAsync(string host, int port, CancellationToken cancellationToken)
    {
        if (IPAddress.TryParse(host, out IPAddress? address)) return new IPEndPoint(address, port);

        IPAddress[] addresses = await Dns.GetHostAddressesAsync(host, AddressFamily.InterNetwork, cancellationToken).ConfigureAwait(false);
        return addresses.Length > 0 ? new IPEndPoint(addresses[0], port) : throw new SocketException((int)SocketError.HostNotFound);
    }

    #endregion
}
