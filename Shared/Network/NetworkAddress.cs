using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace RGB.NET.Devices.Network;

/// <summary>
/// Contains helpers for the configured addresses of network-devices, which are only driven over IPv4.
/// </summary>
internal static class NetworkAddress
{
    #region Methods

    /// <summary>
    /// Splits the specified address into host and port.
    /// </summary>
    /// <param name="address">The host name or IPv4 address, optionally with a port.</param>
    /// <param name="defaultPort">The port used if the address names none.</param>
    /// <param name="host">The host name or IPv4 address.</param>
    /// <param name="port">The port.</param>
    /// <returns><c>true</c> if the address is a valid host name or IPv4 address with an optional port; otherwise, <c>false</c>.</returns>
    internal static bool TryParse(string? address, int defaultPort, out string host, out int port)
    {
        host = null!;
        port = 0;
        if (string.IsNullOrWhiteSpace(address) || address.Contains('/') || address.Contains('?') || address.Contains('#') || address.Contains('@')) return false;

        // The scheme has no default port, so a missing port is -1
        if (!Uri.TryCreate($"device://{address}/", UriKind.Absolute, out Uri? uri)) return false;
        if (uri.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4)) return false;
        if (uri.Port == 0) return false;

        host = uri.DnsSafeHost;
        port = uri.Port < 0 ? defaultPort : uri.Port;
        return true;
    }

    /// <summary>
    /// Resolves the IPv4 address of the specified host.
    /// </summary>
    /// <param name="host">The host name or IPv4 address.</param>
    /// <param name="cancellationToken">The token to cancel the lookup.</param>
    /// <returns>The IPv4 address.</returns>
    /// <exception cref="SocketException">The host name does not resolve to an IPv4 address.</exception>
    internal static async Task<IPAddress> ResolveAsync(string host, CancellationToken cancellationToken)
    {
        if (IPAddress.TryParse(host, out IPAddress? ipAddress)) return ipAddress;

        IPAddress[] addresses = await Dns.GetHostAddressesAsync(host, AddressFamily.InterNetwork, cancellationToken).ConfigureAwait(false);
        return addresses.Length > 0 ? addresses[0] : throw new SocketException((int)SocketError.HostNotFound);
    }

    #endregion
}