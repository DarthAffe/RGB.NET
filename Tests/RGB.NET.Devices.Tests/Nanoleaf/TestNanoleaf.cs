using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace RGB.NET.Devices.Tests.Nanoleaf;

/// <summary>
/// A panel in the layout of a <see cref="TestNanoleaf"/>.
/// </summary>
internal sealed record TestPanel(int Id, float X, float Y, float Orientation = 0, int ShapeType = 2);

/// <summary>
/// A request a <see cref="TestNanoleaf"/> received.
/// </summary>
internal sealed record TestRequest(string Method, string Path, string Body);

/// <summary>
/// A Nanoleaf-device speaking the Open API on a local port. It receives the stream on another free port and names it when the external control starts.
/// Frames sent while the external control is not started are dropped, as the device ignores them.
/// </summary>
internal sealed class TestNanoleaf : IAsyncDisposable
{
    #region Constants

    public const string AUTH_TOKEN = "Q2jE3n1XU8a6bZ3dQ7xPv2Fr0wLm5Ty9";

    private static readonly TimeSpan RECEIVE_TIMEOUT = TimeSpan.FromSeconds(5);

    #endregion

    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly UdpClient _udp;
    private readonly CancellationTokenSource _receiveCts = new();
    private readonly Task _receiveTask;
    private readonly BlockingCollection<byte[]> _frames = [];

    private LocalHttpServer _server;
    private readonly int _httpPort;

    public string Address { get; }

    public int StreamPort { get; }

    public string Name { get; set; } = "Canvas";

    public string SerialNumber { get; set; } = "S18374A0015";

    public string Model { get; set; } = "NL29";

    public string FirmwareVersion { get; set; } = "9.2.4";

    public int GlobalOrientation { get; set; }

    // A row of three Canvas squares
    private readonly List<TestPanel> _panels = [new(10, 50, 50), new(20, 150, 50), new(30, 250, 50)];

    public bool IsOn { get; set; } = true;

    public string Effect { get; set; } = "Northern Lights";

    public string ColorMode { get; set; } = "effect";

    public int Hue { get; set; }

    public int Saturation { get; set; }

    public int ColorTemperature { get; set; } = 4000;

    public bool IsStreaming { get; private set; }

    // The effect named while the external control is started, Light Panels name "*Dynamic*"
    public string StreamingEffect { get; set; } = "*ExtControl*";

    // Light Panels name the stream endpoint, the later devices use 60222 on their address
    public bool NamesStreamEndPoint { get; set; } = true;

    public int ExternalControlFailures { get; set; }

    // The next requests of the info that are refused
    public int InfoFailures { get; set; }

    // The next info is answered with the state at the request, but only once this completes
    private TaskCompletionSource _heldInfo;
    public bool IsInfoHeld => Volatile.Read(ref _heldInfo) == null;

    // The external control is only started once this completes
    public Task ExternalControlDelay { get; set; } = Task.CompletedTask;

    public bool IsPairing { get; set; }

    public string NewToken { get; set; } = "x9vL2mQ8rT4wZ6nB1cD3fG5hJ7kP0sA2";

    public ConcurrentQueue<TestRequest> Requests { get; } = new();

    private int _droppedFrames;
    public int DroppedFrames => _droppedFrames;

    #endregion

    #region Constructors

    public TestNanoleaf()
    {
        _udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        StreamPort = ((IPEndPoint)_udp.Client.LocalEndPoint!).Port;
        _receiveTask = Task.Run(ReceiveLoopAsync);

        _server = LocalHttpServer.Start(HandleAsync);
        _httpPort = _server.Port;
        Address = _server.Authority;
    }

    #endregion

    #region Methods

    // Switched off, so it loses the external control
    public async Task UnplugAsync()
    {
        IsStreaming = false;

        LocalHttpServer server = Interlocked.Exchange(ref _server, null);
        if (server != null)
            await server.DisposeAsync();
    }

    public void Plug() => _server ??= LocalHttpServer.Start(HandleAsync, _httpPort);

    public void ChangePanels(Action<List<TestPanel>> change)
    {
        lock (_lock)
            change(_panels);
    }

    public TestRequest[] GetRequests(string method, string path) => [.. Requests.Where(x => (x.Method == method) && (x.Path == path))];

    public int ExternalControlStarts => Requests.Count(x => x.Body.Contains("extControl", StringComparison.Ordinal));

    /// <summary>
    /// Selects an effect in the app, the external control ends.
    /// </summary>
    public void PickEffect(string effect)
    {
        lock (_lock)
            (Effect, ColorMode, IsStreaming) = (effect, "effect", false);
    }

    /// <summary>
    /// Sets a color in the app, the external control ends.
    /// </summary>
    public void PickColor(int hue, int saturation)
    {
        lock (_lock)
            (Hue, Saturation, Effect, ColorMode, IsStreaming) = (hue, saturation, "*Solid*", "hs", false);
    }

    public TaskCompletionSource HoldInfo() => _heldInfo = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    private async Task HandleAsync(HttpContext context)
    {
        string body;
        using (StreamReader reader = new(context.Request.Body))
            body = await reader.ReadToEndAsync();

        string path = context.Request.Path.Value ?? "";
        string method = context.Request.Method;
        Requests.Enqueue(new TestRequest(method, path, body));

        if ((method == "POST") && (path == "/api/v1/new"))
        {
            if (!IsPairing)
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }

            await WriteJsonAsync(context, $$"""{"auth_token":"{{NewToken}}"}""");
            return;
        }

        string prefix = $"/api/v1/{AUTH_TOKEN}";
        if (!path.StartsWith(prefix, StringComparison.Ordinal))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        switch (method, path[prefix.Length..].Trim('/'))
        {
            case ("GET", ""):
                if (InfoFailures > 0)
                {
                    InfoFailures--;
                    context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                    return;
                }

                string info = GetInfo();
                if (Interlocked.Exchange(ref _heldInfo, null) is { } held)
                    await held.Task;

                await WriteJsonAsync(context, info);
                return;

            case ("DELETE", ""):
                context.Response.StatusCode = StatusCodes.Status204NoContent;
                return;

            case ("PUT", "state"):
                SetState(JsonDocument.Parse(body).RootElement);
                context.Response.StatusCode = StatusCodes.Status204NoContent;
                return;

            case ("PUT", "effects"):
                await SetEffectAsync(context, JsonDocument.Parse(body).RootElement);
                return;

            default:
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
        }
    }

    private void SetState(JsonElement state)
    {
        lock (_lock)
        {
            if (state.TryGetProperty("on", out JsonElement on))
                IsOn = on.GetProperty("value").GetBoolean();

            if (state.TryGetProperty("hue", out JsonElement hue))
            {
                Hue = hue.GetProperty("value").GetInt32();
                (ColorMode, Effect, IsStreaming) = ("hs", "*Solid*", false);
            }

            if (state.TryGetProperty("sat", out JsonElement saturation))
            {
                Saturation = saturation.GetProperty("value").GetInt32();
                (ColorMode, Effect, IsStreaming) = ("hs", "*Solid*", false);
            }

            if (state.TryGetProperty("ct", out JsonElement temperature))
            {
                ColorTemperature = temperature.GetProperty("value").GetInt32();
                (ColorMode, Effect, IsStreaming) = ("ct", "*Solid*", false);
            }
        }
    }

    private async Task SetEffectAsync(HttpContext context, JsonElement effects)
    {
        if (effects.TryGetProperty("select", out JsonElement select))
        {
            lock (_lock)
                (Effect, ColorMode, IsStreaming) = (select.GetString(), "effect", false);

            context.Response.StatusCode = StatusCodes.Status204NoContent;
            return;
        }

        JsonElement write = effects.GetProperty("write");
        bool isExternalControl = (write.GetProperty("command").GetString() == "display") && (write.GetProperty("animType").GetString() == "extControl")
                              && write.TryGetProperty("extControlVersion", out JsonElement version) && (version.GetString() == "v2");
        if (!isExternalControl || (ExternalControlFailures > 0))
        {
            if (isExternalControl)
                ExternalControlFailures--;

            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        await ExternalControlDelay;
        lock (_lock)
            (Effect, ColorMode, IsStreaming) = (StreamingEffect, "effect", true);

        if (NamesStreamEndPoint)
            await WriteJsonAsync(context, $$"""{"streamControlIpAddr":"127.0.0.1","streamControlPort":{{StreamPort}},"streamControlProtocol":"udp"}""");
        else
            context.Response.StatusCode = StatusCodes.Status204NoContent;
    }

    private static async Task WriteJsonAsync(HttpContext context, string json)
    {
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsync(json);
    }

    private string GetInfo()
    {
        lock (_lock)
            return JsonSerializer.Serialize(new
                                            {
                                                name = Name,
                                                serialNo = SerialNumber,
                                                manufacturer = "Nanoleaf",
                                                firmwareVersion = FirmwareVersion,
                                                hardwareVersion = "2.0-4",
                                                model = Model,
                                                discovery = new { },
                                                effects = new { effectsList = new[] { "Northern Lights", "Flames" }, select = Effect },
                                                firmwareUpgrade = new { },
                                                panelLayout = new
                                                              {
                                                                  globalOrientation = new { value = GlobalOrientation, max = 360, min = 0 },
                                                                  layout = new
                                                                           {
                                                                               numPanels = _panels.Count,
                                                                               sideLength = 0,
                                                                               positionData = _panels.Select(p => new { panelId = p.Id, x = p.X, y = p.Y, o = p.Orientation, shapeType = p.ShapeType }).ToArray()
                                                                           }
                                                              },
                                                state = new
                                                        {
                                                            brightness = new { value = 100, max = 100, min = 0 },
                                                            colorMode = ColorMode,
                                                            ct = new { value = ColorTemperature, max = 6500, min = 1200 },
                                                            hue = new { value = Hue, max = 360, min = 0 },
                                                            on = new { value = IsOn },
                                                            sat = new { value = Saturation, max = 100, min = 0 }
                                                        }
                                            });
    }

    private async Task ReceiveLoopAsync()
    {
        while (!_receiveCts.IsCancellationRequested)
        {
            UdpReceiveResult result;
            try
            {
                result = await _udp.ReceiveAsync(_receiveCts.Token);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
            catch (SocketException)
            {
                continue;
            }

            if (IsStreaming)
                _frames.Add(result.Buffer);
            else
                Interlocked.Increment(ref _droppedFrames);
        }
    }

    public byte[] Receive(Func<byte[], bool> condition)
    {
        using CancellationTokenSource cts = new(RECEIVE_TIMEOUT);
        while (true)
        {
            byte[] frame = _frames.Take(cts.Token);
            if (condition(frame)) return frame;
        }
    }

    public byte[][] ReceiveAvailable()
    {
        List<byte[]> frames = [];
        while (_frames.TryTake(out byte[] frame))
            frames.Add(frame);

        return [.. frames];
    }

    public static (int Id, byte R, byte G, byte B, byte W, int TransitionTime)[] ReadFrame(byte[] frame)
    {
        int count = BinaryPrimitives.ReadUInt16BigEndian(frame);
        (int, byte, byte, byte, byte, int)[] panels = new (int, byte, byte, byte, byte, int)[count];
        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> panel = frame.AsSpan(2 + (i * 8), 8);
            panels[i] = (BinaryPrimitives.ReadUInt16BigEndian(panel), panel[2], panel[3], panel[4], panel[5], BinaryPrimitives.ReadUInt16BigEndian(panel[6..]));
        }

        return panels;
    }

    public static bool IsAll(byte[] frame, byte r, byte g, byte b) => ReadFrame(frame).All(x => (x.R == r) && (x.G == g) && (x.B == b));

    public async ValueTask DisposeAsync()
    {
        await UnplugAsync();

        await _receiveCts.CancelAsync();
        _udp.Dispose();
        await _receiveTask;

        _receiveCts.Dispose();
        _frames.Dispose();
    }

    #endregion
}
