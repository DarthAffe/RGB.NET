using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Org.BouncyCastle.Tls;

namespace RGB.NET.Devices.PhilipsHue;

/// <inheritdoc />
/// <summary>
/// Represents the DTLS session the colors are streamed to a bridge through.
/// </summary>
/// <remarks>
/// The bridge only accepts the session while the streaming to the entertainment configuration is started.
/// </remarks>
internal sealed class PhilipsHueStream : IDisposable
{
    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly DtlsTransport _transport;
    private bool _isDisposed;

    #endregion

    #region Constructors

    private PhilipsHueStream(DtlsTransport transport)
    {
        this._transport = transport;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Connects to the bridge at the specified endpoint.
    /// </summary>
    /// <param name="endPoint">The endpoint of the bridge, see <see cref="PhilipsHueAPI.STREAM_PORT"/>.</param>
    /// <param name="identity">The id of the application, see <see cref="PhilipsHueAPI.GetApplicationIdAsync"/>.</param>
    /// <param name="clientKey">The decoded client key.</param>
    /// <param name="cancellationToken">The token to cancel the handshake.</param>
    /// <returns>The session.</returns>
    /// <exception cref="TlsException">The handshake failed or timed out.</exception>
    /// <exception cref="OperationCanceledException">The handshake was cancelled.</exception>
    internal static async Task<PhilipsHueStream> ConnectAsync(IPEndPoint endPoint, string identity, byte[] clientKey, CancellationToken cancellationToken)
    {
        Socket socket = new(endPoint.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
        PhilipsHueDatagramTransport datagrams = new(socket);

        DtlsTransport transport;
        try
        {
            // Only sets the peer, nothing is sent
            socket.Connect(endPoint);

            // The handshake blocks, closing the socket ends it
            await using (cancellationToken.Register(datagrams.Close))
                transport = await Task.Run(() => new DtlsClientProtocol().Connect(new PhilipsHueDtlsClient(identity, clientKey), datagrams), CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (cancellationToken.IsCancellationRequested)
        {
            datagrams.Close();
            throw new OperationCanceledException("The handshake with the Philips Hue bridge was cancelled.", ex, cancellationToken);
        }
        catch
        {
            datagrams.Close();
            throw;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            transport.Close();
            cancellationToken.ThrowIfCancellationRequested();
        }

        return new PhilipsHueStream(transport);
    }

    /// <summary>
    /// Sends the specified message.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <exception cref="ObjectDisposedException">The session is closed.</exception>
    /// <exception cref="TlsException">The session failed.</exception>
    /// <exception cref="SocketException">The message could not be sent.</exception>
    internal void Send(byte[] message)
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            _transport.Send(message, 0, message.Length);
        }
    }

    /// <summary>
    /// Ends the session, the bridge is told with a close notify.
    /// </summary>
    public void Dispose()
    {
        lock (_lock)
        {
            if (_isDisposed) return;
            _isDisposed = true;

            // Errors are ignored, the socket is closed in any case
            _transport.Close();
        }
    }

    #endregion
}
