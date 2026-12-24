using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using RGB.NET.Devices.PhilipsHue;

namespace RGB.NET.Devices.Tests.PhilipsHue;

/// <summary>
/// A channel of a <see cref="TestEntertainmentConfiguration"/>.
/// </summary>
internal sealed record TestChannel(int Id, float X, float Y, float Z = 0);

/// <summary>
/// An entertainment configuration of a <see cref="TestPhilipsHue"/>.
/// </summary>
internal sealed class TestEntertainmentConfiguration(string id, string name, params TestChannel[] channels)
{
    public string Id { get; } = id;

    public string Name { get; set; } = name;

    public List<TestChannel> Channels { get; } = [.. channels];

    // "active" while an application streams to it
    public bool IsActive { get; set; }

    // Started by the provider, not by another application
    public bool IsStartedByProvider { get; set; }
}

/// <summary>
/// A request a <see cref="TestPhilipsHue"/> received.
/// </summary>
internal sealed record TestHueRequest(string Method, string Path, string Body);

/// <summary>
/// A bridge speaking the CLIP API version 2 over HTTPS on a free local port, and the Entertainment API through the shared <see cref="TestHueStreamServer"/> on port 2100.
/// Like a real bridge it accepts a DTLS session only while the streaming to a configuration is started.
/// </summary>
internal sealed class TestPhilipsHue : IAsyncDisposable
{
    #region Constants

    public const string BRIDGE_ID = "001788fffe4a5b6c";
    public const string CONFIGURATION_ID = "1a8d99cc-967b-44f2-9202-43f976c0fa6b";
    public const string OTHER_CONFIGURATION_ID = "6f6c2e4b-8f0e-4d3a-9b9a-2c1d5e7f8a90";

    private static readonly TimeSpan RECEIVE_TIMEOUT = TimeSpan.FromSeconds(5);

    #endregion

    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly X509Certificate2 _certificate;
    private readonly BlockingCollection<byte[]> _messages = [];
    private readonly List<TestHueStreamSession> _sessions = [];
    private bool _isRegistered;

    private LocalHttpServer _server;
    private readonly int _httpPort;

    public string Address { get; }

    // Unique, so the fakes of one process are told apart by the stream server
    public string ApplicationKey { get; } = $"rgbnet-{Guid.NewGuid():N}";

    // Identifies the application in the stream, null for a bridge that does not tell it
    public string ApplicationId { get; set; } = Guid.NewGuid().ToString();

    public string ClientKey { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    public string BridgeId { get; set; } = BRIDGE_ID;

    // A TV area with three lights: left, right and behind the couch
    public List<TestEntertainmentConfiguration> Configurations { get; } = [new(CONFIGURATION_ID, "TV area", new TestChannel(0, -1, 1), new TestChannel(1, 1, 1), new TestChannel(2, 0, -1))];

    public bool IsLinkButtonPressed { get; set; }

    public int StartFailures { get; set; }

    public ConcurrentQueue<TestHueRequest> Requests { get; } = new();

    public int OpenSessions
    {
        get
        {
            lock (_lock)
                return _sessions.Count;
        }
    }

    private int _closeNotifies;
    public int CloseNotifies => _closeNotifies;

    /// <summary>
    /// Gets a value indicating whether the bridge accepts a DTLS session, the provider started the streaming to a configuration.
    /// </summary>
    public bool AcceptsStream
    {
        get
        {
            lock (_lock)
                return (_server != null) && Configurations.Any(x => x.IsActive && x.IsStartedByProvider);
        }
    }

    public TestEntertainmentConfiguration Configuration => Configurations.Single(x => x.Id == CONFIGURATION_ID);

    #endregion

    #region Constructors

    public TestPhilipsHue(bool isTrusted = true)
    {
        _certificate = isTrusted ? TestHueCertificates.Bridge : TestHueCertificates.Untrusted;

        TestHueStreamServer.Register(this);
        _isRegistered = true;

        _server = Start(0);
        _httpPort = _server.Port;
        Address = _server.Authority;
    }

    #endregion

    #region Methods

    private LocalHttpServer Start(int port) => LocalHttpServer.Start(HandleAsync, port, HttpProtocols.Http1, _certificate);

    // Switched off, so it forgets the streaming
    public async Task UnplugAsync()
    {
        LocalHttpServer server;
        lock (_lock)
        {
            server = _server;
            _server = null;
        }

        EndStream();
        if (server != null)
            await server.DisposeAsync();
    }

    public void Plug()
    {
        lock (_lock)
            _server ??= Start(_httpPort);
    }

    /// <summary>
    /// Ends the streaming from the side of the bridge, like after a few seconds without colors.
    /// </summary>
    public void EndStream()
    {
        lock (_lock)
        {
            foreach (TestEntertainmentConfiguration configuration in Configurations)
                (configuration.IsActive, configuration.IsStartedByProvider) = (false, false);

            foreach (TestHueStreamSession session in _sessions)
                session.End();
        }
    }

    /// <summary>
    /// Lets another application stream to the configuration, or stop doing so.
    /// </summary>
    public void SetStreamedByOtherApplication(bool isStreamed)
    {
        lock (_lock)
            (Configuration.IsActive, Configuration.IsStartedByProvider) = (isStreamed, false);
    }

    public void Change(Action<TestPhilipsHue> change)
    {
        lock (_lock)
            change(this);
    }

    public TestHueRequest[] GetRequests(string method, string path) => [.. Requests.Where(x => (x.Method == method) && (x.Path == path))];

    public TestHueRequest[] GetActions(string action)
        => [.. GetRequests("PUT", $"/clip/v2/resource/entertainment_configuration/{CONFIGURATION_ID}").Where(x => x.Body.Contains($"\"{action}\"", StringComparison.Ordinal))];

    internal void OnSessionOpened(TestHueStreamSession session)
    {
        lock (_lock)
            _sessions.Add(session);
    }

    internal void OnSessionClosed(TestHueStreamSession session)
    {
        lock (_lock)
            _sessions.Remove(session);

        if (session.IsCloseNotified)
            Interlocked.Increment(ref _closeNotifies);
    }

    internal void OnMessage(byte[] message)
    {
        // A bridge that is off or stopped the streaming drops the stream
        if (AcceptsStream)
            _messages.Add(message);
    }

    private async Task HandleAsync(HttpContext context)
    {
        string body;
        using (StreamReader reader = new(context.Request.Body))
            body = await reader.ReadToEndAsync();

        string path = context.Request.Path.Value ?? "";
        string method = context.Request.Method;
        Requests.Enqueue(new TestHueRequest(method, path, body));

        if ((method == "POST") && (path == "/api"))
        {
            await WriteJsonAsync(context, IsLinkButtonPressed
                                              ? $$$"""[{"success":{"username":"{{{ApplicationKey}}}","clientkey":"{{{ClientKey}}}"}}]"""
                                              : """[{"error":{"type":101,"address":"","description":"link button not pressed"}}]""");
            return;
        }

        if (context.Request.Headers[PhilipsHueAPI.APPLICATION_KEY_HEADER] != ApplicationKey)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await WriteJsonAsync(context, """{"errors":[{"description":"unauthorized user"}],"data":[]}""");
            return;
        }

        if ((method == "GET") && (path == "/auth/v1"))
        {
            if (ApplicationId == null)
                context.Response.StatusCode = StatusCodes.Status404NotFound;
            else
                context.Response.Headers["hue-application-id"] = ApplicationId;

            return;
        }

        const string CONFIGURATIONS = "/clip/v2/resource/entertainment_configuration";
        if ((method == "GET") && (path == "/clip/v2/resource/bridge"))
        {
            await WriteJsonAsync(context, $$"""{"errors":[],"data":[{"id":"7a2b6c5d-1e3f-4a5b-8c9d-0e1f2a3b4c5d","bridge_id":"{{BridgeId}}","type":"bridge"}]}""");
            return;
        }

        if ((method == "GET") && (path == CONFIGURATIONS))
        {
            lock (_lock)
                body = JsonSerializer.Serialize(new { errors = Array.Empty<object>(), data = Configurations.Select(ToJson).ToArray() });

            await WriteJsonAsync(context, body);
            return;
        }

        TestEntertainmentConfiguration configuration = path.StartsWith($"{CONFIGURATIONS}/", StringComparison.Ordinal)
                                                           ? Configurations.FirstOrDefault(x => x.Id == path[(CONFIGURATIONS.Length + 1)..])
                                                           : null;
        if (configuration == null)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            await WriteJsonAsync(context, """{"errors":[{"description":"Not Found"}],"data":[]}""");
            return;
        }

        if (method == "GET")
        {
            lock (_lock)
                body = JsonSerializer.Serialize(new { errors = Array.Empty<object>(), data = new[] { ToJson(configuration) } });

            await WriteJsonAsync(context, body);
            return;
        }

        string action = JsonDocument.Parse(body).RootElement.GetProperty("action").GetString();
        if ((action == "start") && (StartFailures > 0))
        {
            StartFailures--;
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await WriteJsonAsync(context, """{"errors":[{"description":"service unavailable"}],"data":[]}""");
            return;
        }

        if (action == "start")
            lock (_lock)
                (configuration.IsActive, configuration.IsStartedByProvider) = (true, true);
        else
            EndStream();

        await WriteJsonAsync(context, $$"""{"errors":[],"data":[{"rid":"{{configuration.Id}}","rtype":"entertainment_configuration"}]}""");
    }

    private static object ToJson(TestEntertainmentConfiguration configuration)
        => new
           {
               id = configuration.Id,
               type = "entertainment_configuration",
               metadata = new { name = configuration.Name },
               name = configuration.Name,
               configuration_type = "screen",
               status = configuration.IsActive ? "active" : "inactive",
               channels = configuration.Channels.Select(x => new { channel_id = x.Id, position = new { x = x.X, y = x.Y, z = x.Z }, members = Array.Empty<object>() }).ToArray()
           };

    private static async Task WriteJsonAsync(HttpContext context, string json)
    {
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsync(json);
    }

    public byte[] Receive(Func<byte[], bool> condition)
    {
        using CancellationTokenSource cts = new(RECEIVE_TIMEOUT);
        while (true)
        {
            byte[] message = _messages.Take(cts.Token);
            if (condition(message)) return message;
        }
    }

    public byte[][] ReceiveAvailable()
    {
        List<byte[]> messages = [];
        while (_messages.TryTake(out byte[] message))
            messages.Add(message);

        return [.. messages];
    }

    public static string ConfigurationIdOf(byte[] message) => Encoding.ASCII.GetString(message, PhilipsHueFrame.CONFIGURATION_ID_OFFSET, PhilipsHueFrame.CONFIGURATION_ID_LENGTH);

    public static (int Id, ushort R, ushort G, ushort B)[] ChannelsOf(byte[] message)
    {
        int count = (message.Length - PhilipsHueFrame.HEADER_SIZE) / PhilipsHueFrame.CHANNEL_SIZE;
        (int, ushort, ushort, ushort)[] channels = new (int, ushort, ushort, ushort)[count];
        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> channel = message.AsSpan(PhilipsHueFrame.HEADER_SIZE + (i * PhilipsHueFrame.CHANNEL_SIZE), PhilipsHueFrame.CHANNEL_SIZE);
            channels[i] = (channel[0], BinaryPrimitives.ReadUInt16BigEndian(channel[1..]), BinaryPrimitives.ReadUInt16BigEndian(channel[3..]), BinaryPrimitives.ReadUInt16BigEndian(channel[5..]));
        }

        return channels;
    }

    public static bool IsAll(byte[] message, ushort r, ushort g, ushort b) => ChannelsOf(message).All(x => (x.R == r) && (x.G == g) && (x.B == b));

    public async ValueTask DisposeAsync()
    {
        await UnplugAsync();

        if (_isRegistered)
        {
            _isRegistered = false;
            TestHueStreamServer.Unregister(this);
        }

        _messages.Dispose();
    }

    #endregion
}
