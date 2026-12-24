using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;
using RGB.NET.Devices.Network;

namespace RGB.NET.Devices.PhilipsHue;

/// <summary>
/// Represents the part of the API of a bridge the provider uses, the CLIP API version 2 and the registration of version 1.
/// </summary>
/// <remarks>
/// The bridges are only driven over IPv4, the stream goes to the IPv4 address of the bridge.
/// </remarks>
internal static class PhilipsHueAPI
{
    #region Constants

    /// <summary>
    /// The port of the API if the address names none.
    /// </summary>
    internal const int DEFAULT_PORT = 443;

    /// <summary>
    /// The UDP port the bridge receives the stream on.
    /// </summary>
    internal const int STREAM_PORT = 2100;

    /// <summary>
    /// The header the application key is sent in.
    /// </summary>
    internal const string APPLICATION_KEY_HEADER = "hue-application-key";

    /// <summary>
    /// The header the bridge answers the id of the application in.
    /// </summary>
    private const string APPLICATION_ID_HEADER = "hue-application-id";

    /// <summary>
    /// The status of an entertainment configuration an application streams to.
    /// </summary>
    internal const string STATUS_ACTIVE = "active";

    private static readonly PhilipsHueActionRequest START = new() { Action = "start" };
    private static readonly PhilipsHueActionRequest STOP = new() { Action = "stop" };

    #endregion

    #region Methods

    /// <summary>
    /// Gets the base address of the API of the bridge at the specified address.
    /// </summary>
    /// <param name="address">The host name or IPv4 address of the bridge, optionally with the port of the API.</param>
    /// <param name="baseAddress">The base address of the API, like "https://192.168.0.42/".</param>
    /// <returns><c>true</c> if the address is a valid host name or IPv4 address with an optional port; otherwise, <c>false</c>.</returns>
    internal static bool TryGetBaseAddress(string? address, out Uri baseAddress)
    {
        baseAddress = null!;
        if (!NetworkAddress.TryParse(address, DEFAULT_PORT, out string host, out int port)) return false;

        baseAddress = new UriBuilder(Uri.UriSchemeHttps, host, port, "/").Uri;
        return true;
    }

    /// <summary>
    /// Creates a client trusting the certificates of the bridges.
    /// </summary>
    /// <param name="timeout">The time a request may take.</param>
    /// <param name="roots">The roots the certificates of the bridges are signed with.</param>
    /// <returns>The client.</returns>
    internal static HttpClient CreateClient(TimeSpan timeout, X509Certificate2Collection roots)
    {
        SocketsHttpHandler handler = new()
                                     {
                                         SslOptions = { RemoteCertificateValidationCallback = (_, certificate, chain, errors) => PhilipsHueCertificates.IsTrusted(certificate, chain, errors, roots) },

                                         // The bridges allow only a few connections, they are not kept for long
                                         PooledConnectionIdleTimeout = TimeSpan.FromSeconds(30)
                                     };

        return NetworkClient.Create(timeout, handler);
    }

    /// <summary>
    /// Gets the id of the bridge.
    /// </summary>
    /// <param name="client">The client sending the request.</param>
    /// <param name="baseAddress">The base address of the API, see <see cref="TryGetBaseAddress"/>.</param>
    /// <param name="applicationKey">The application key.</param>
    /// <param name="cancellationToken">The token to cancel the request.</param>
    /// <returns>The id in lower case, like "001788fffe4a5b6c".</returns>
    /// <exception cref="HttpRequestException">The bridge did not answer or answered with an error.</exception>
    /// <exception cref="InvalidDataException">The answer contains no id.</exception>
    internal static async Task<string> GetBridgeIdAsync(HttpClient client, Uri baseAddress, string applicationKey, CancellationToken cancellationToken)
    {
        PhilipsHueResponse<PhilipsHueBridgeResource> response = await GetAsync(client, new Uri(baseAddress, "clip/v2/resource/bridge"), applicationKey,
                                                                               PhilipsHueJsonContext.Default.PhilipsHueResponsePhilipsHueBridgeResource, cancellationToken).ConfigureAwait(false);

        string? bridgeId = response.Data?.FirstOrDefault()?.BridgeId;
        return string.IsNullOrWhiteSpace(bridgeId) ? throw new InvalidDataException("The Philips Hue bridge returned no bridge id.") : bridgeId.Trim().ToLowerInvariant();
    }

    /// <summary>
    /// Gets the id of the application with the specified key, it identifies the application in the stream.
    /// </summary>
    /// <param name="client">The client sending the request.</param>
    /// <param name="baseAddress">The base address of the API.</param>
    /// <param name="applicationKey">The application key.</param>
    /// <param name="cancellationToken">The token to cancel the request.</param>
    /// <returns>The id, <c>null</c> if the bridge does not tell it.</returns>
    /// <exception cref="HttpRequestException">The bridge did not answer.</exception>
    internal static async Task<string?> GetApplicationIdAsync(HttpClient client, Uri baseAddress, string applicationKey, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, new Uri(baseAddress, "auth/v1"));
        request.Headers.Add(APPLICATION_KEY_HEADER, applicationKey);

        using HttpResponseMessage response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode || !response.Headers.TryGetValues(APPLICATION_ID_HEADER, out IEnumerable<string>? values)) return null;

        string? applicationId = values.FirstOrDefault();
        return string.IsNullOrWhiteSpace(applicationId) ? null : applicationId;
    }

    /// <summary>
    /// Gets all entertainment configurations of the bridge.
    /// </summary>
    /// <param name="client">The client sending the request.</param>
    /// <param name="baseAddress">The base address of the API.</param>
    /// <param name="applicationKey">The application key.</param>
    /// <param name="cancellationToken">The token to cancel the request.</param>
    /// <returns>The configurations.</returns>
    /// <exception cref="HttpRequestException">The bridge did not answer or answered with an error.</exception>
    internal static async Task<List<PhilipsHueEntertainmentConfigurationResource>> GetEntertainmentConfigurationsAsync(HttpClient client, Uri baseAddress, string applicationKey,
                                                                                                                       CancellationToken cancellationToken)
    {
        PhilipsHueResponse<PhilipsHueEntertainmentConfigurationResource> response = await GetAsync(client, new Uri(baseAddress, "clip/v2/resource/entertainment_configuration"), applicationKey,
                                                                                                    PhilipsHueJsonContext.Default.PhilipsHueResponsePhilipsHueEntertainmentConfigurationResource,
                                                                                                    cancellationToken).ConfigureAwait(false);
        return response.Data ?? [];
    }

    /// <summary>
    /// Gets the entertainment configuration with the specified id.
    /// </summary>
    /// <param name="client">The client sending the request.</param>
    /// <param name="baseAddress">The base address of the API.</param>
    /// <param name="applicationKey">The application key.</param>
    /// <param name="id">The id of the configuration.</param>
    /// <param name="cancellationToken">The token to cancel the request.</param>
    /// <returns>The configuration.</returns>
    /// <exception cref="HttpRequestException">The bridge did not answer or answered with an error.</exception>
    /// <exception cref="InvalidDataException">The answer contains no configuration.</exception>
    internal static async Task<PhilipsHueEntertainmentConfigurationResource> GetEntertainmentConfigurationAsync(HttpClient client, Uri baseAddress, string applicationKey, string id,
                                                                                                                CancellationToken cancellationToken)
    {
        PhilipsHueResponse<PhilipsHueEntertainmentConfigurationResource> response = await GetAsync(client, GetConfigurationAddress(baseAddress, id), applicationKey,
                                                                                                    PhilipsHueJsonContext.Default.PhilipsHueResponsePhilipsHueEntertainmentConfigurationResource,
                                                                                                    cancellationToken).ConfigureAwait(false);

        return response.Data?.FirstOrDefault() ?? throw new InvalidDataException($"The Philips Hue bridge returned no entertainment configuration '{id}'.");
    }

    /// <summary>
    /// Starts or stops the streaming to the entertainment configuration with the specified id.
    /// </summary>
    /// <remarks>
    /// The stream is only received while the streaming is started.
    /// </remarks>
    /// <param name="client">The client sending the request.</param>
    /// <param name="baseAddress">The base address of the API.</param>
    /// <param name="applicationKey">The application key.</param>
    /// <param name="id">The id of the configuration.</param>
    /// <param name="isStreaming"><c>true</c> to start the streaming, <c>false</c> to stop it.</param>
    /// <param name="cancellationToken">The token to cancel the request.</param>
    /// <returns>A task that completes when the bridge answered.</returns>
    /// <exception cref="HttpRequestException">The bridge did not answer or answered with an error.</exception>
    internal static async Task SetStreamingAsync(HttpClient client, Uri baseAddress, string applicationKey, string id, bool isStreaming, CancellationToken cancellationToken)
    {
        // Not JsonContent, it is sent chunked and embedded servers do not all read that
        using ByteArrayContent content = new(JsonSerializer.SerializeToUtf8Bytes(isStreaming ? START : STOP, PhilipsHueJsonContext.Default.PhilipsHueActionRequest));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");

        using HttpRequestMessage request = new(HttpMethod.Put, GetConfigurationAddress(baseAddress, id)) { Content = content };
        request.Headers.Add(APPLICATION_KEY_HEADER, applicationKey);

        using HttpResponseMessage response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);

        PhilipsHueResponse<PhilipsHueResourceReference>? answer = await response.Content.ReadFromJsonAsync(PhilipsHueJsonContext.Default.PhilipsHueResponsePhilipsHueResourceReference,
                                                                                                           cancellationToken).ConfigureAwait(false);
        ThrowOnErrors(answer?.Errors, response.StatusCode);
    }

    /// <summary>
    /// Registers an application with the bridge.
    /// </summary>
    /// <param name="client">The client sending the request.</param>
    /// <param name="baseAddress">The base address of the API.</param>
    /// <param name="address">The address of the bridge as configured, for the exception.</param>
    /// <param name="deviceType">The name the application is shown with, "{application name}#{device name}".</param>
    /// <param name="cancellationToken">The token to cancel the request.</param>
    /// <returns>The application key and the client key.</returns>
    /// <exception cref="PhilipsHueLinkButtonException">The link button of the bridge is not pressed.</exception>
    /// <exception cref="HttpRequestException">The bridge did not answer or answered with another error.</exception>
    /// <exception cref="InvalidDataException">The answer contains no keys.</exception>
    internal static async Task<PhilipsHueCredentials> RegisterAsync(HttpClient client, Uri baseAddress, string address, string deviceType, CancellationToken cancellationToken)
    {
        PhilipsHueRegistrationRequest registration = new() { DeviceType = deviceType, GenerateClientKey = true };
        using ByteArrayContent content = new(JsonSerializer.SerializeToUtf8Bytes(registration, PhilipsHueJsonContext.Default.PhilipsHueRegistrationRequest));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");

        using HttpResponseMessage response = await client.PostAsync(new Uri(baseAddress, "api"), content, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        List<PhilipsHueRegistrationResult>? results = await response.Content.ReadFromJsonAsync(PhilipsHueJsonContext.Default.ListPhilipsHueRegistrationResult, cancellationToken).ConfigureAwait(false);
        PhilipsHueRegistrationResult? result = results?.FirstOrDefault();

        if (result?.Error is { } error)
        {
            if (error.Type == PhilipsHueRegistrationError.LINK_BUTTON_NOT_PRESSED) throw new PhilipsHueLinkButtonException(address);
            throw new HttpRequestException($"The Philips Hue bridge refused the registration: {error.Description} (error {error.Type}).");
        }

        PhilipsHueRegistrationSuccess? success = result?.Success;
        if (string.IsNullOrWhiteSpace(success?.UserName) || string.IsNullOrWhiteSpace(success.ClientKey))
            throw new InvalidDataException("The Philips Hue bridge returned no application key and client key. Bridges older than version 2 cannot stream.");

        return new PhilipsHueCredentials(success.UserName, success.ClientKey);
    }

    private static Uri GetConfigurationAddress(Uri baseAddress, string id) => new(baseAddress, $"clip/v2/resource/entertainment_configuration/{Uri.EscapeDataString(id)}");

    private static async Task<T> GetAsync<T>(HttpClient client, Uri address, string applicationKey, JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken)
        where T : class
    {
        using HttpRequestMessage request = new(HttpMethod.Get, address);
        request.Headers.Add(APPLICATION_KEY_HEADER, applicationKey);

        using HttpResponseMessage response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);

        return await response.Content.ReadFromJsonAsync(typeInfo, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidDataException("The Philips Hue bridge returned no data.");
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode) return;

        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new HttpRequestException("The Philips Hue bridge did not accept the application key. Register again with PhilipsHueBridge.RegisterAsync.", null, response.StatusCode);

        // The bridge describes most errors in the body
        List<PhilipsHueError>? errors = null;
        try
        {
            errors = (await response.Content.ReadFromJsonAsync(PhilipsHueJsonContext.Default.PhilipsHueResponsePhilipsHueResourceReference, cancellationToken).ConfigureAwait(false))?.Errors;
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException) { }

        ThrowOnErrors(errors, response.StatusCode);
        response.EnsureSuccessStatusCode();
    }

    private static void ThrowOnErrors(List<PhilipsHueError>? errors, HttpStatusCode statusCode)
    {
        if ((errors == null) || (errors.Count == 0)) return;

        string descriptions = string.Join(" ", errors.Select(x => x.Description).Where(x => !string.IsNullOrWhiteSpace(x)));
        throw new HttpRequestException($"The Philips Hue bridge answered with an error: {descriptions}", null, statusCode);
    }

    #endregion
}
