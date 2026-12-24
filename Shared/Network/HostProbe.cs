using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace RGB.NET.Devices.Network;

/// <summary>
/// Represents the probe for receivers that do not answer, they are present as long as their host name resolves.
/// </summary>
/// <param name="logUnresolved">Logs that a host name did not resolve. It is called once until the host name resolves again.</param>
internal sealed class HostProbe(Action<Exception, string> logUnresolved)
{
    #region Properties & Fields

    private readonly ReportedAddresses _unresolved = new();

    #endregion

    #region Methods

    /// <summary>
    /// Resolves the endpoint of the specified receiver.
    /// </summary>
    /// <param name="hostname">The host name or IP address of the receiver.</param>
    /// <param name="port">The port of the receiver.</param>
    /// <param name="setEndPoint">Takes the endpoint of the receiver.</param>
    /// <param name="cancellationToken">The token to cancel the lookup.</param>
    /// <returns><c>true</c> if the receiver has an endpoint; otherwise, <c>false</c>.</returns>
    internal async ValueTask<bool> ProbeAsync(string hostname, int port, Action<IPEndPoint> setEndPoint, CancellationToken cancellationToken)
    {
        try
        {
            // Most receivers only listen on IPv4, so it is preferred
            IPAddress address = await NetworkAddress.ResolveAsync(hostname, AddressFamily.Unspecified, cancellationToken).ConfigureAwait(false);
            setEndPoint(new IPEndPoint(address, port));

            _unresolved.Remove(hostname);
            return true;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            if (_unresolved.Add(hostname))
                logUnresolved(ex, hostname);

            return false;
        }
    }

    /// <summary>
    /// Forgets which host names did not resolve, so they are logged again.
    /// </summary>
    internal void Reset() => _unresolved.Clear();

    #endregion
}
