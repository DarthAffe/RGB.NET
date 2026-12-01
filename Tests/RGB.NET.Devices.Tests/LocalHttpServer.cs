using System;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace RGB.NET.Devices.Tests;

/// <summary>
/// A real HTTP server on a free loopback port, for the providers talking to a local service or a device in the network.
/// </summary>
internal sealed class LocalHttpServer : IAsyncDisposable
{
    #region Properties & Fields

    private readonly WebApplication _app;

    /// <summary>
    /// Gets the host and port the server listens on, like "127.0.0.1:51234".
    /// </summary>
    public string Authority { get; }

    #endregion

    #region Constructors

    private LocalHttpServer(WebApplication app)
    {
        this._app = app;

        Authority = new Uri(app.Urls.Single()).Authority;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Starts a server answering every request with the specified handler.
    /// </summary>
    public static LocalHttpServer Start(RequestDelegate handle)
    {
        WebApplicationBuilder builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseKestrelCore().ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));

        WebApplication app = builder.Build();
        app.Run(handle);
        app.StartAsync().GetAwaiter().GetResult();

        return new LocalHttpServer(app);
    }

    /// <summary>
    /// Stops the server at once, open requests are aborted and the port refuses connections.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync(new CancellationToken(true));
        await _app.DisposeAsync();
    }

    #endregion
}
