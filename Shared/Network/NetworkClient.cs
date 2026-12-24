using System;
using System.Net.Http;

namespace RGB.NET.Devices.Network;

/// <summary>
/// Creates the clients for the HTTP APIs of network-devices.
/// </summary>
internal static class NetworkClient
{
    #region Constants

    // The answers are a few KiB, a host at the address that sends more is not a device
    private const int MAX_RESPONSE_SIZE = 1024 * 1024;

    #endregion

    #region Methods

    /// <summary>
    /// Creates a client that sends its requests directly to the devices.
    /// </summary>
    /// <param name="timeout">The time a request may take.</param>
    /// <param name="handler">The handler sending the requests, a new one if it is <c>null</c>.</param>
    /// <returns>The client.</returns>
    internal static HttpClient Create(TimeSpan timeout, SocketsHttpHandler? handler = null)
    {
        handler ??= new SocketsHttpHandler();

        // The devices are in the local network, a proxy would only see their tokens
        handler.UseProxy = false;

        return new HttpClient(handler) { Timeout = timeout, MaxResponseContentBufferSize = MAX_RESPONSE_SIZE };
    }

    #endregion
}
