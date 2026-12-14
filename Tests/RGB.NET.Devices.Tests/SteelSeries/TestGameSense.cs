using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace RGB.NET.Devices.Tests.SteelSeries;

/// <summary>
/// A GameSense API on a loopback port that records the requests it gets, instead of SteelSeries GG.
/// Like SteelSeries GG it writes its address to a coreProps.json and gets another port every time it starts.
/// </summary>
internal sealed class TestGameSense : IAsyncDisposable
{
    #region Properties & Fields

    private readonly ConcurrentQueue<(string Path, string Body)> _requests = new();
    private LocalHttpServer _server;

    /// <summary>
    /// Gets the path of the coreProps.json telling the address.
    /// </summary>
    public string CorePropsPath { get; } = Path.GetTempFileName();

    /// <summary>
    /// Gets the requests in the order they arrived.
    /// </summary>
    public (string Path, string Body)[] Requests => [.. _requests];

    /// <summary>
    /// Gets or sets the status code of the responses.
    /// </summary>
    public HttpStatusCode StatusCode { get; set; } = HttpStatusCode.OK;

    /// <summary>
    /// Gets or sets a value indicating whether the requests do not get a response until they are aborted.
    /// </summary>
    public bool IsHanging { get; set; }

    #endregion

    #region Constructors

    public TestGameSense()
    {
        Start();
    }

    #endregion

    #region Methods

    /// <summary>
    /// Starts SteelSeries GG on a new port.
    /// </summary>
    public void Start()
    {
        _server = LocalHttpServer.Start(HandleAsync);
        File.WriteAllText(CorePropsPath, $$"""{"address":"{{_server.Authority}}","encrypted_address":"127.0.0.1:51235"}""");
    }

    /// <summary>
    /// Stops SteelSeries GG. The coreProps.json stays with the address that refuses connections now.
    /// </summary>
    public async Task StopAsync()
    {
        LocalHttpServer server = Interlocked.Exchange(ref _server, null);
        if (server != null)
            await server.DisposeAsync();
    }

    private async Task HandleAsync(HttpContext context)
    {
        using (StreamReader reader = new(context.Request.Body, Encoding.UTF8))
            _requests.Enqueue((context.Request.Path, await reader.ReadToEndAsync()));

        if (IsHanging)
            await Task.Delay(Timeout.Infinite, context.RequestAborted);

        context.Response.StatusCode = (int)StatusCode;
        await context.Response.WriteAsync(StatusCode == HttpStatusCode.OK ? "{}" : """{"error":"Test"}""");
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        File.Delete(CorePropsPath);
    }

    #endregion
}
