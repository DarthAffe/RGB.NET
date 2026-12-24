// ReSharper disable UnusedMember.Global

using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using RGB.NET.Devices.Network;

namespace RGB.NET.Devices.Nanoleaf;

/// <summary>
/// Contains the pairing with Nanoleaf-devices, the auth token is needed in the <see cref="NanoleafDeviceDefinition"/>.
/// </summary>
/// <remarks>
/// To pair a device hold its power button for 5 to 7 seconds until the LEDs flash, then call <see cref="RequestTokenAsync"/> within 30 seconds.
/// Skylight has no button, its pairing is started in the Nanoleaf app with "Connect to API" in the settings of the device.
/// A token stays valid until it is deleted or the device is reset.
/// </remarks>
public static class NanoleafAuthorization
{
    #region Constants

    private static readonly TimeSpan REQUEST_TIMEOUT = TimeSpan.FromSeconds(10);

    #endregion

    #region Methods

    /// <summary>
    /// Requests a new auth token from the device at the specified address.
    /// </summary>
    /// <param name="address">The host name or IPv4 address of the device, optionally with the port of its Open API.</param>
    /// <param name="cancellationToken">The token to cancel the request.</param>
    /// <returns>The auth token.</returns>
    /// <exception cref="ArgumentException">The address is not a host name or IPv4 address with an optional port.</exception>
    /// <exception cref="NanoleafPairingException">The device is not in pairing mode.</exception>
    /// <exception cref="HttpRequestException">The device did not answer or answered with another error.</exception>
    /// <exception cref="InvalidDataException">The answer contains no token.</exception>
    public static async Task<string> RequestTokenAsync(string address, CancellationToken cancellationToken = default)
    {
        Uri baseAddress = GetBaseAddress(address);

        using HttpClient client = NetworkClient.Create(REQUEST_TIMEOUT);
        return await NanoleafAPI.RequestTokenAsync(client, baseAddress, address, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Deletes the specified auth token on the device at the specified address, so it cannot be used anymore.
    /// </summary>
    /// <param name="address">The host name or IPv4 address of the device, optionally with the port of its Open API.</param>
    /// <param name="authToken">The auth token to delete.</param>
    /// <param name="cancellationToken">The token to cancel the request.</param>
    /// <returns>A task that completes when the token is deleted.</returns>
    /// <exception cref="ArgumentException">The address is not a host name or IPv4 address with an optional port or the token is empty.</exception>
    /// <exception cref="HttpRequestException">The device did not answer or answered with an error.</exception>
    public static async Task DeleteTokenAsync(string address, string authToken, CancellationToken cancellationToken = default)
    {
        Uri baseAddress = GetBaseAddress(address);
        ArgumentException.ThrowIfNullOrWhiteSpace(authToken);

        using HttpClient client = NetworkClient.Create(REQUEST_TIMEOUT);
        await NanoleafAPI.DeleteTokenAsync(client, NanoleafAPI.GetApiAddress(baseAddress, authToken), cancellationToken).ConfigureAwait(false);
    }

    private static Uri GetBaseAddress(string address)
        => NanoleafAPI.TryGetBaseAddress(address, out Uri baseAddress) ? baseAddress : throw new ArgumentException($"'{address}' is not a host name or IPv4 address with an optional port.", nameof(address));

    #endregion
}
