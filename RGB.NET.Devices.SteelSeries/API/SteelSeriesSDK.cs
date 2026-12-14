using System;
using System.Buffers;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.SteelSeries.API;

/// <summary>
/// Represents the connection to the GameSense API of SteelSeries GG (SteelSeries Engine).
/// </summary>
/// <remarks>
/// Every session gets its own HTTP-client.
/// </remarks>
internal sealed class SteelSeriesSDK
{
    #region Constants

    private const string GAME_NAME = "RGBNET";
    private const string GAME_DISPLAYNAME = "RGB.NET";
    private const string EVENT_NAME = "UPDATELEDS";

    private const string CORE_PROPS_WINDOWS = "%PROGRAMDATA%/SteelSeries/SteelSeries Engine 3/coreProps.json";
    private const string CORE_PROPS_OSX = "/Library/Application Support/SteelSeries Engine 3/coreProps.json";

    // SteelSeries GG runs on the same machine and accepts at once, Windows only refuses a closed port after seconds
    private static readonly TimeSpan CONNECT_TIMEOUT = TimeSpan.FromMilliseconds(500);

    private static readonly Uri GAME_METADATA = new("game_metadata", UriKind.Relative);
    private static readonly Uri LOAD_GOLISP_HANDLERS = new("load_golisp_handlers", UriKind.Relative);
    private static readonly Uri GAME_EVENT = new("game_event", UriKind.Relative);
    private static readonly Uri GAME_HEARTBEAT = new("game_heartbeat", UriKind.Relative);
    private static readonly Uri STOP_GAME = new("stop_game", UriKind.Relative);

    private static readonly JsonEncodedText GAME_PROPERTY = JsonEncodedText.Encode("game");
    private static readonly JsonEncodedText GAME_DISPLAYNAME_PROPERTY = JsonEncodedText.Encode("game_display_name");
    private static readonly JsonEncodedText GOLISP_PROPERTY = JsonEncodedText.Encode("golisp");
    private static readonly JsonEncodedText EVENT_PROPERTY = JsonEncodedText.Encode("event");
    private static readonly JsonEncodedText DATA_PROPERTY = JsonEncodedText.Encode("data");
    private static readonly JsonEncodedText VALUE_PROPERTY = JsonEncodedText.Encode("value");
    private static readonly JsonEncodedText COLORS_PROPERTY = JsonEncodedText.Encode("colors");
    private static readonly JsonEncodedText ZONES_PROPERTY = JsonEncodedText.Encode("zones");
    private static readonly JsonEncodedText GAME = JsonEncodedText.Encode(GAME_NAME);
    private static readonly JsonEncodedText EVENT = JsonEncodedText.Encode(EVENT_NAME);

    private static readonly JsonEncodedText[] ZONES = [.. Enum.GetValues<SteelSeriesLedId>().Select(x => JsonEncodedText.Encode(x.GetAPIName()))];

    internal static readonly string HANDLER = $"""
                                               (define (getZone x)
                                                 (case x
                                               {string.Join('\n', Enum.GetValues<SteelSeriesLedId>().Select(x => $"    ((\"{x.GetAPIName()}\") {x.GetAPIName()}:)"))}
                                                 ))

                                               (handler "{EVENT_NAME}"
                                                 (lambda (data)
                                                   (let* ((device (value: data))
                                                          (zones (zones: data))
                                                          (colors (colors: data)))
                                                     (on-device device show-on-zones: colors (map (lambda (x) (getZone x)) zones)))))

                                               (add-event-per-key-zone-use "{EVENT_NAME}" "all")
                                               {string.Join('\n', Enum.GetValues<SteelSeriesDeviceType>().Where(x => x != SteelSeriesDeviceType.PerKey).Select(x => $"(add-event-zone-use-with-specifier \"{EVENT_NAME}\" \"all\" \"{x.GetAPIName()}\")"))}

                                               (add-custom-zone '("non-us-backslash" 100))
                                               (add-custom-zone '("num-5" 93))
                                               (add-custom-zone '("fn" 240))
                                               (add-custom-zone '("power" 102))
                                               """; //HACK DarthAffe 07.10.2021: Custom zone to workaround a SDK-issue (https://github.com/SteelSeries/gamesense-sdk/issues/85)

    // The bodies of heartbeat and stop are the metadata of the game as well
    private static readonly byte[] GAME_JSON = CreateJson(writer =>
                                                          {
                                                              writer.WriteString(GAME_PROPERTY, GAME);
                                                              writer.WriteString(GAME_DISPLAYNAME_PROPERTY, GAME_DISPLAYNAME);
                                                          });

    private static readonly byte[] HANDLER_JSON = CreateJson(writer =>
                                                             {
                                                                 writer.WriteString(GAME_PROPERTY, GAME);
                                                                 writer.WriteString(GOLISP_PROPERTY, HANDLER);
                                                             });

    #endregion

    #region Properties & Fields

    private readonly TimeSpan _timeout;
    private volatile HttpClient? _client;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="SteelSeriesSDK"/> class.
    /// </summary>
    /// <param name="timeout">The time a request may take.</param>
    internal SteelSeriesSDK(TimeSpan timeout)
    {
        this._timeout = timeout;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Gets the default location of the coreProps.json telling the address of the GameSense API.
    /// </summary>
    /// <returns>The path of the coreProps.json.</returns>
    /// <exception cref="PlatformNotSupportedException">SteelSeries GG does not exist on this platform.</exception>
    internal static string GetDefaultCorePropsPath()
    {
        if (OperatingSystem.IsWindows()) return Environment.ExpandEnvironmentVariables(CORE_PROPS_WINDOWS);
        if (OperatingSystem.IsMacOS()) return CORE_PROPS_OSX;

        throw new PlatformNotSupportedException("SteelSeries GG only exists on Windows and macOS.");
    }

    /// <summary>
    /// Reads the address of the GameSense API and registers the game and its handler.
    /// </summary>
    /// <remarks>
    /// A connected session is replaced.
    /// </remarks>
    /// <param name="corePropsPath">The path of the coreProps.json telling the address.</param>
    /// <param name="cancellationToken">The token to cancel the connect.</param>
    /// <exception cref="RGBDeviceException">The address is missing or the API refused the registration.</exception>
    internal async ValueTask ConnectAsync(string corePropsPath, CancellationToken cancellationToken)
    {
        if (!File.Exists(corePropsPath))
            throw new RGBDeviceException($"The GameSense address '{corePropsPath}' does not exist. SteelSeries GG needs to be running.") { Kind = ProviderProblemKind.ServiceUnavailable };

        byte[] coreProps = await File.ReadAllBytesAsync(corePropsPath, cancellationToken).ConfigureAwait(false);
        Uri address = GetAddress(coreProps);

        HttpClient client = new(new SocketsHttpHandler { ConnectCallback = ConnectAsync })
                            {
                                BaseAddress = address,
                                Timeout = _timeout
                            };

        try
        {
            await RegisterAsync(client, GAME_METADATA, GAME_JSON, cancellationToken).ConfigureAwait(false);
            await RegisterAsync(client, LOAD_GOLISP_HANDLERS, HANDLER_JSON, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            client.Dispose();
            throw;
        }

        Interlocked.Exchange(ref _client, client)?.Dispose();
    }

    /// <summary>
    /// Stops the game and closes the session.
    /// </summary>
    /// <remarks>
    /// SteelSeries GG shows its own lighting again afterwards.
    /// </remarks>
    /// <param name="cancellationToken">The token to cancel the disconnect.</param>
    internal async ValueTask DisconnectAsync(CancellationToken cancellationToken)
    {
        HttpClient? client = Interlocked.Exchange(ref _client, null);
        if (client == null) return;

        try
        {
            using HttpResponseMessage response = await client.PostAsync(STOP_GAME, CreateContent(GAME_JSON), cancellationToken).ConfigureAwait(false);
        }
        // A lost session has no API to stop the game at
        catch (HttpRequestException) { }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { }
        finally
        {
            client.Dispose();
        }
    }

    /// <summary>
    /// Sends the specified event.
    /// </summary>
    /// <param name="json">The event, as written by <see cref="WriteEvent"/>.</param>
    /// <returns>The result of the request.</returns>
    internal UpdateResult TriggerEvent(ReadOnlyMemory<byte> json) => Send(GAME_EVENT, json);

    /// <summary>
    /// Keeps the game active.
    /// </summary>
    /// <remarks>
    /// SteelSeries GG falls back to its own lighting if it does not hear from the game for a while.
    /// </remarks>
    /// <returns>The result of the request.</returns>
    internal UpdateResult SendHeartbeat() => Send(GAME_HEARTBEAT, GAME_JSON);

    /// <summary>
    /// Writes the event showing the specified colors on the zones of a device type.
    /// </summary>
    /// <param name="writer">The writer to write the event to.</param>
    /// <param name="deviceType">The device type the event is shown on.</param>
    /// <param name="updates">The zones and their colors.</param>
    internal static void WriteEvent(Utf8JsonWriter writer, SteelSeriesDeviceType deviceType, ReadOnlySpan<LedUpdate<SteelSeriesLedId>> updates)
    {
        writer.WriteStartObject();
        writer.WriteString(GAME_PROPERTY, GAME);
        writer.WriteString(EVENT_PROPERTY, EVENT);

        writer.WriteStartObject(DATA_PROPERTY);
        writer.WriteString(VALUE_PROPERTY, deviceType.GetAPIName());

        writer.WriteStartArray(COLORS_PROPERTY);
        foreach (LedUpdate<SteelSeriesLedId> update in updates)
        {
            writer.WriteStartArray();
            writer.WriteNumberValue(update.Color.R8);
            writer.WriteNumberValue(update.Color.G8);
            writer.WriteNumberValue(update.Color.B8);
            writer.WriteEndArray();
        }
        writer.WriteEndArray();

        writer.WriteStartArray(ZONES_PROPERTY);
        foreach (LedUpdate<SteelSeriesLedId> update in updates)
            writer.WriteStringValue(ZONES[(int)update.Key]);
        writer.WriteEndArray();

        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    private UpdateResult Send(Uri path, ReadOnlyMemory<byte> json)
    {
        HttpClient? client = _client;
        if (client == null) return UpdateResult.SessionLost;

        using HttpRequestMessage request = new(HttpMethod.Post, path);
        request.Content = CreateContent(json);

        try
        {
            using HttpResponseMessage response = client.Send(request);
            return response.IsSuccessStatusCode ? UpdateResult.Ok : UpdateResult.Retry;
        }
        // SteelSeries GG stopped or restarted on another port, the next session reads the address again
        catch (HttpRequestException)
        {
            return UpdateResult.SessionLost;
        }
        // Timed out
        catch (OperationCanceledException)
        {
            return UpdateResult.Retry;
        }
    }

    // A connect that does not get through means SteelSeries GG is not running, so it loses the session like a refused one instead of timing out like a slow answer
    private static async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        Socket socket = new(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(CONNECT_TIMEOUT);

            await socket.ConnectAsync(context.DnsEndPoint, timeout.Token).ConfigureAwait(false);
            return new NetworkStream(socket, true);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            socket.Dispose();
            throw new SocketException((int)SocketError.ConnectionRefused);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private static async Task RegisterAsync(HttpClient client, Uri path, byte[] json, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await client.PostAsync(path, CreateContent(json), cancellationToken).ConfigureAwait(false);
        if (response.IsSuccessStatusCode) return;

        string error = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        throw new RGBDeviceException($"Failed to register '{path}' at GameSense. (StatusCode: {(int)response.StatusCode}, {error})") { Kind = ProviderProblemKind.ServiceUnavailable };
    }

    /// <summary>
    /// Gets the address of the GameSense API from the specified coreProps.json.
    /// </summary>
    /// <param name="coreProps">The content of the coreProps.json.</param>
    /// <returns>The address.</returns>
    /// <exception cref="RGBDeviceException">The file contains no valid address.</exception>
    internal static Uri GetAddress(ReadOnlySpan<byte> coreProps)
    {
        string? address;
        try
        {
            Utf8JsonReader reader = new(coreProps);
            using JsonDocument document = JsonDocument.ParseValue(ref reader);
            address = document.RootElement.ValueKind == JsonValueKind.Object
                   && document.RootElement.TryGetProperty("address", out JsonElement element)
                   && (element.ValueKind == JsonValueKind.String)
                          ? element.GetString()
                          : null;
        }
        catch (JsonException ex)
        {
            throw new RGBDeviceException("The coreProps.json of SteelSeries GG is invalid.", ex);
        }

        if (string.IsNullOrWhiteSpace(address)) throw new RGBDeviceException("The coreProps.json of SteelSeries GG contains no address.");

        if (!address.StartsWith("http://", StringComparison.Ordinal))
            address = "http://" + address;

        if (!Uri.TryCreate(address, UriKind.Absolute, out Uri? uri)) throw new RGBDeviceException($"The GameSense address '{address}' is invalid.");
        return uri;
    }

    private static ReadOnlyMemoryContent CreateContent(ReadOnlyMemory<byte> json)
        => new(json) { Headers = { ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" } } };

    private static byte[] CreateJson(Action<Utf8JsonWriter> writeProperties)
    {
        ArrayBufferWriter<byte> buffer = new();
        using (Utf8JsonWriter writer = new(buffer))
        {
            writer.WriteStartObject();
            writeProperties(writer);
            writer.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }

    #endregion
}
