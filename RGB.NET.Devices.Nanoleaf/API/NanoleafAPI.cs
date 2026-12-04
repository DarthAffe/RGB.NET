using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;

namespace RGB.NET.Devices.Nanoleaf;

/// <summary>
/// Represents the part of the Nanoleaf Open API the provider uses.
/// </summary>
/// <remarks>
/// The devices are only driven over IPv4, the stream goes to the IPv4 address of the device.
/// </remarks>
internal static class NanoleafAPI
{
    #region Constants

    /// <summary>
    /// The port of the Open API if the address names none.
    /// </summary>
    internal const int DEFAULT_PORT = 16021;

    /// <summary>
    /// The UDP port the stream is sent to if the device does not name one.
    /// </summary>
    internal const int STREAM_PORT = 60222;

    private static readonly NanoleafEffectsRequest START_EXTERNAL_CONTROL = new() { Write = new NanoleafEffectCommand { Command = "display", AnimationType = "extControl", ExternalControlVersion = "v2" } };

    #endregion

    #region Methods

    /// <summary>
    /// Gets the base address of the Open API of the device at the specified address.
    /// </summary>
    /// <param name="address">The host name or IPv4 address of the device, optionally with the port of the Open API.</param>
    /// <param name="baseAddress">The base address of the API, like "http://192.168.0.42:16021/api/v1/".</param>
    /// <returns><c>true</c> if the address is a valid host name or IPv4 address with an optional port; otherwise, <c>false</c>.</returns>
    internal static bool TryGetBaseAddress(string? address, out Uri baseAddress)
    {
        baseAddress = null!;
        if (string.IsNullOrWhiteSpace(address) || address.Contains('/') || address.Contains('?') || address.Contains('#') || address.Contains('@')) return false;

        // The scheme has no default port, so a missing port is -1
        if (!Uri.TryCreate($"nanoleaf://{address}/", UriKind.Absolute, out Uri? uri)) return false;
        if (uri.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4)) return false;
        if (uri.Port == 0) return false;

        baseAddress = new UriBuilder(Uri.UriSchemeHttp, uri.DnsSafeHost, uri.Port < 0 ? DEFAULT_PORT : uri.Port, "/api/v1/").Uri;
        return true;
    }

    /// <summary>
    /// Gets the address of the API of a device for the specified auth token.
    /// </summary>
    /// <param name="baseAddress">The base address of the API, see <see cref="TryGetBaseAddress"/>.</param>
    /// <param name="authToken">The auth token.</param>
    /// <returns>The address, like "http://192.168.0.42:16021/api/v1/{auth_token}/".</returns>
    internal static Uri GetApiAddress(Uri baseAddress, string authToken) => new(baseAddress, $"{Uri.EscapeDataString(authToken)}/");

    /// <summary>
    /// Resolves the IPv4 address of the host of the specified address.
    /// </summary>
    /// <param name="address">The address of the API.</param>
    /// <param name="cancellationToken">The token to cancel the lookup.</param>
    /// <returns>The IPv4 address.</returns>
    /// <exception cref="SocketException">The host name does not resolve to an IPv4 address.</exception>
    internal static async Task<IPAddress> ResolveAsync(Uri address, CancellationToken cancellationToken)
    {
        if (IPAddress.TryParse(address.DnsSafeHost, out IPAddress? ipAddress)) return ipAddress;

        IPAddress[] addresses = await Dns.GetHostAddressesAsync(address.DnsSafeHost, AddressFamily.InterNetwork, cancellationToken).ConfigureAwait(false);
        return addresses.Length > 0 ? addresses[0] : throw new SocketException((int)SocketError.HostNotFound);
    }

    /// <summary>
    /// Gets all information about the device.
    /// </summary>
    /// <param name="client">The client sending the request.</param>
    /// <param name="apiAddress">The address of the API, see <see cref="GetApiAddress"/>.</param>
    /// <param name="cancellationToken">The token to cancel the request.</param>
    /// <returns>The data returned by the device.</returns>
    /// <exception cref="HttpRequestException">The device did not answer or answered with an error.</exception>
    /// <exception cref="InvalidDataException">The answer is empty.</exception>
    internal static async Task<NanoleafInfo> GetInfoAsync(HttpClient client, Uri apiAddress, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await client.GetAsync(apiAddress, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(response);

        return await response.Content.ReadFromJsonAsync(NanoleafJsonContext.Default.NanoleafInfo, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidDataException("The Nanoleaf device returned no info.");
    }

    /// <summary>
    /// Switches the device on or off.
    /// </summary>
    /// <param name="client">The client sending the request.</param>
    /// <param name="apiAddress">The address of the API.</param>
    /// <param name="isOn">A value indicating whether the device is switched on.</param>
    /// <param name="cancellationToken">The token to cancel the request.</param>
    /// <returns>A task that completes when the device answered.</returns>
    /// <exception cref="HttpRequestException">The device did not answer or answered with an error.</exception>
    internal static Task SetPowerAsync(HttpClient client, Uri apiAddress, bool isOn, CancellationToken cancellationToken)
        => PutAsync(client, new Uri(apiAddress, "state"), new NanoleafStateRequest { On = new NanoleafSwitch { Value = isOn } }, NanoleafJsonContext.Default.NanoleafStateRequest, cancellationToken);

    /// <summary>
    /// Shows a single color set by hue and saturation.
    /// </summary>
    /// <param name="client">The client sending the request.</param>
    /// <param name="apiAddress">The address of the API.</param>
    /// <param name="hue">The hue from 0 to 360.</param>
    /// <param name="saturation">The saturation from 0 to 100.</param>
    /// <param name="cancellationToken">The token to cancel the request.</param>
    /// <returns>A task that completes when the device answered.</returns>
    /// <exception cref="HttpRequestException">The device did not answer or answered with an error.</exception>
    internal static Task SetHueAsync(HttpClient client, Uri apiAddress, int hue, int saturation, CancellationToken cancellationToken)
        => PutAsync(client, new Uri(apiAddress, "state"), new NanoleafStateRequest { Hue = new NanoleafLevel { Value = hue }, Saturation = new NanoleafLevel { Value = saturation } },
                    NanoleafJsonContext.Default.NanoleafStateRequest, cancellationToken);

    /// <summary>
    /// Shows white of the specified color temperature.
    /// </summary>
    /// <param name="client">The client sending the request.</param>
    /// <param name="apiAddress">The address of the API.</param>
    /// <param name="colorTemperature">The color temperature in kelvin.</param>
    /// <param name="cancellationToken">The token to cancel the request.</param>
    /// <returns>A task that completes when the device answered.</returns>
    /// <exception cref="HttpRequestException">The device did not answer or answered with an error.</exception>
    internal static Task SetColorTemperatureAsync(HttpClient client, Uri apiAddress, int colorTemperature, CancellationToken cancellationToken)
        => PutAsync(client, new Uri(apiAddress, "state"), new NanoleafStateRequest { ColorTemperature = new NanoleafLevel { Value = colorTemperature } },
                    NanoleafJsonContext.Default.NanoleafStateRequest, cancellationToken);

    /// <summary>
    /// Selects the effect with the specified name.
    /// </summary>
    /// <param name="client">The client sending the request.</param>
    /// <param name="apiAddress">The address of the API.</param>
    /// <param name="name">The name of the effect.</param>
    /// <param name="cancellationToken">The token to cancel the request.</param>
    /// <returns>A task that completes when the device answered.</returns>
    /// <exception cref="HttpRequestException">The device did not answer or answered with an error.</exception>
    internal static Task SelectEffectAsync(HttpClient client, Uri apiAddress, string name, CancellationToken cancellationToken)
        => PutAsync(client, new Uri(apiAddress, "effects"), new NanoleafEffectsRequest { Select = name }, NanoleafJsonContext.Default.NanoleafEffectsRequest, cancellationToken);

    /// <summary>
    /// Starts the external control, the device shows the colors of the stream from then on.
    /// </summary>
    /// <remarks>
    /// The stream is version 2, which all devices but the first Light Panels firmware receive.
    /// </remarks>
    /// <param name="client">The client sending the request.</param>
    /// <param name="apiAddress">The address of the API.</param>
    /// <param name="cancellationToken">The token to cancel the request.</param>
    /// <returns>The endpoint the device named for the stream, <c>null</c> if it named none.</returns>
    /// <exception cref="HttpRequestException">The device did not answer or answered with an error.</exception>
    internal static async Task<IPEndPoint?> StartExternalControlAsync(HttpClient client, Uri apiAddress, CancellationToken cancellationToken)
    {
        byte[] answer = await PutAsync(client, new Uri(apiAddress, "effects"), START_EXTERNAL_CONTROL, NanoleafJsonContext.Default.NanoleafEffectsRequest, cancellationToken).ConfigureAwait(false);
        return ReadStreamEndPoint(answer);
    }

    /// <summary>
    /// Reads the endpoint for the stream from the answer to the start of the external control.
    /// </summary>
    /// <remarks>
    /// Light Panels name it, the later devices answer without a body and receive the stream at <see cref="STREAM_PORT"/>.
    /// </remarks>
    /// <param name="answer">The body of the answer.</param>
    /// <returns>The endpoint, <c>null</c> if the answer names none.</returns>
    internal static IPEndPoint? ReadStreamEndPoint(ReadOnlySpan<byte> answer)
    {
        if (answer.Trim(" \t\r\n"u8).IsEmpty) return null;

        NanoleafStreamControl? streamControl;
        try
        {
            streamControl = JsonSerializer.Deserialize(answer, NanoleafJsonContext.Default.NanoleafStreamControl);
        }
        catch (JsonException)
        {
            // Any other answer means the device took the request
            return null;
        }

        if ((streamControl == null) || !IPAddress.TryParse(streamControl.Address, out IPAddress? address) || (address.AddressFamily != AddressFamily.InterNetwork)) return null;
        if (streamControl.Port is <= 0 or > ushort.MaxValue) return null;

        return new IPEndPoint(address, streamControl.Port);
    }

    /// <summary>
    /// Requests a new auth token from a device in pairing mode.
    /// </summary>
    /// <param name="client">The client sending the request.</param>
    /// <param name="baseAddress">The base address of the API, see <see cref="TryGetBaseAddress"/>.</param>
    /// <param name="address">The address of the device as configured, for the exception.</param>
    /// <param name="cancellationToken">The token to cancel the request.</param>
    /// <returns>The auth token.</returns>
    /// <exception cref="NanoleafPairingException">The device is not in pairing mode.</exception>
    /// <exception cref="HttpRequestException">The device did not answer or answered with another error.</exception>
    /// <exception cref="InvalidDataException">The answer contains no token.</exception>
    internal static async Task<string> RequestTokenAsync(HttpClient client, Uri baseAddress, string address, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await client.PostAsync(new Uri(baseAddress, "new"), null, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) throw new NanoleafPairingException(address);
        response.EnsureSuccessStatusCode();

        NanoleafAuthToken? token = await response.Content.ReadFromJsonAsync(NanoleafJsonContext.Default.NanoleafAuthToken, cancellationToken).ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(token?.Token) ? throw new InvalidDataException("The Nanoleaf device returned no auth token.") : token.Token;
    }

    /// <summary>
    /// Deletes an auth token, so it cannot be used anymore.
    /// </summary>
    /// <param name="client">The client sending the request.</param>
    /// <param name="apiAddress">The address of the API with the token, see <see cref="GetApiAddress"/>.</param>
    /// <param name="cancellationToken">The token to cancel the request.</param>
    /// <returns>A task that completes when the device answered.</returns>
    /// <exception cref="HttpRequestException">The device did not answer or answered with an error.</exception>
    internal static async Task DeleteTokenAsync(HttpClient client, Uri apiAddress, CancellationToken cancellationToken)
    {
        // Without the trailing slash, as the docs write it
        using HttpResponseMessage response = await client.DeleteAsync(new Uri(apiAddress.AbsoluteUri.TrimEnd('/')), cancellationToken).ConfigureAwait(false);
        EnsureSuccess(response);
    }

    private static async Task<byte[]> PutAsync<T>(HttpClient client, Uri address, T request, JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken)
    {
        // Not JsonContent, it is sent chunked and embedded servers do not all read that
        using ByteArrayContent content = new(JsonSerializer.SerializeToUtf8Bytes(request, typeInfo));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");

        using HttpResponseMessage response = await client.PutAsync(address, content, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(response);

        return await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
    }

    private static void EnsureSuccess(HttpResponseMessage response)
    {
        if (response.StatusCode == HttpStatusCode.Unauthorized)
            throw new HttpRequestException("The Nanoleaf device did not accept the auth token. Request a new one with NanoleafAuthorization.RequestTokenAsync.", null, HttpStatusCode.Unauthorized);

        response.EnsureSuccessStatusCode();
    }

    #endregion
}
