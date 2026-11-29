using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace RGB.NET.Devices.Tests.SteelSeries;

/// <summary>
/// A GameSense API that records the requests it gets, instead of SteelSeries GG.
/// </summary>
internal sealed class TestGameSense : HttpMessageHandler
{
    #region Properties & Fields

    private readonly ConcurrentQueue<(Uri Uri, string Body)> _requests = new();

    /// <summary>
    /// Gets the requests in the order they arrived.
    /// </summary>
    public (Uri Uri, string Body)[] Requests => [.. _requests];

    /// <summary>
    /// Gets or sets the status code of the responses.
    /// </summary>
    public HttpStatusCode StatusCode { get; set; } = HttpStatusCode.OK;

    /// <summary>
    /// Gets or sets the exception thrown instead of a response, <c>null</c> to respond.
    /// </summary>
    public Exception Failure { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the requests don't get a response until they are canceled.
    /// </summary>
    public bool IsHanging { get; set; }

    #endregion

    #region Methods

    /// <summary>
    /// Writes a coreProps.json with the specified address to a new temporary file.
    /// </summary>
    /// <param name="address">The address of the API.</param>
    /// <returns>The path of the file.</returns>
    public static string WriteCoreProps(string address = "127.0.0.1:51234")
    {
        string path = Path.GetTempFileName();
        File.WriteAllText(path, $$"""{"address":"{{address}}","encrypted_address":"127.0.0.1:51235"}""");
        return path;
    }

    protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using (StreamReader reader = new(request.Content!.ReadAsStream(cancellationToken), Encoding.UTF8))
            _requests.Enqueue((request.RequestUri!, reader.ReadToEnd()));

        if (IsHanging)
        {
            cancellationToken.WaitHandle.WaitOne(TimeSpan.FromSeconds(10));
            cancellationToken.ThrowIfCancellationRequested();
        }

        if (Failure != null) throw Failure;

        return new HttpResponseMessage(StatusCode) { Content = new StringContent(StatusCode == HttpStatusCode.OK ? "{}" : """{"error":"Test"}""") };
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        => Task.FromResult(Send(request, cancellationToken));

    #endregion
}
