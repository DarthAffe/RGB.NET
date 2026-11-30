using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;

namespace RGB.NET.Devices.WLED.API;

/// <summary>
/// Represents the part of the WLED-JSON-API the provider uses.
/// </summary>
internal static class WledAPI
{
    #region Methods

    /// <summary>
    /// Gets the base address of the JSON-API of the device at the specified address.
    /// </summary>
    /// <param name="address">The host name or IP address of the device, optionally with the port of its web server.</param>
    /// <param name="baseAddress">The base address of the API.</param>
    /// <returns><c>true</c> if the address is a valid host with an optional port; otherwise, <c>false</c>.</returns>
    internal static bool TryGetBaseAddress(string? address, out Uri baseAddress)
    {
        baseAddress = null!;
        if (string.IsNullOrWhiteSpace(address) || address.Contains('/') || address.Contains('?') || address.Contains('#') || address.Contains('@')) return false;
        if (!Uri.TryCreate($"http://{address}/", UriKind.Absolute, out Uri? uri)) return false;

        baseAddress = uri;
        return true;
    }

    /// <summary>
    /// Gets the data returned by the 'info' endpoint of the device.
    /// </summary>
    /// <param name="client">The client sending the request.</param>
    /// <param name="baseAddress">The base address of the API, see <see cref="TryGetBaseAddress"/>.</param>
    /// <param name="cancellationToken">The token to cancel the request.</param>
    /// <returns>The data returned by the device.</returns>
    /// <exception cref="HttpRequestException">The device didn't answer or answered with an error.</exception>
    /// <exception cref="InvalidDataException">The answer is empty.</exception>
    internal static async Task<WledInfo> GetInfoAsync(HttpClient client, Uri baseAddress, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await client.GetAsync(new Uri(baseAddress, "json/info"), cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync(WledJsonContext.Default.WledInfo, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidDataException("The WLED device returned no info.");
    }

    #endregion
}
