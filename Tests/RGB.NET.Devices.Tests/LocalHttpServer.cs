using System;
using System.Linq;
using System.Net;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;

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

    /// <summary>
    /// Gets the port the server listens on.
    /// </summary>
    public int Port { get; }

    #endregion

    #region Constructors

    private LocalHttpServer(WebApplication app)
    {
        this._app = app;

        Uri address = new(app.Urls.Single());
        Authority = address.Authority;
        Port = address.Port;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Starts a server answering every request with the specified handler.
    /// </summary>
    /// <param name="handle">The handler of the requests.</param>
    /// <param name="port">The port to listen on, 0 for a free one. A stopped server can be started again on its port.</param>
    /// <param name="protocols">The HTTP versions the server speaks, without TLS HTTP/2 needs to be the only one.</param>
    /// <param name="certificate">The certificate the server speaks HTTPS with, <c>null</c> for plain HTTP.</param>
    public static LocalHttpServer Start(RequestDelegate handle, int port = 0, HttpProtocols protocols = HttpProtocols.Http1, X509Certificate2 certificate = null)
    {
        WebApplicationBuilder builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseKestrelCore().ConfigureKestrel(options => options.Listen(IPAddress.Loopback, port, listen =>
                                                                                                             {
                                                                                                                 listen.Protocols = protocols;
                                                                                                                 if (certificate != null)
                                                                                                                     listen.UseHttps(certificate);
                                                                                                             }));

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
