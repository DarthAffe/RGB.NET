using System;
using System.Net.Sockets;
using System.Threading;
using Org.BouncyCastle.Tls;

namespace RGB.NET.Devices.PhilipsHue;

/// <inheritdoc />
/// <summary>
/// Represents the datagrams of a connected UDP socket, the DTLS session runs on them.
/// </summary>
internal sealed class PhilipsHueDatagramTransport : DatagramTransport
{
    #region Constants

    // The largest UDP payload that is not fragmented on an ethernet
    private const int SEND_LIMIT = 1472;

    private const int RECEIVE_LIMIT = 4096;

    #endregion

    #region Properties & Fields

    private readonly Socket _socket;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="PhilipsHueDatagramTransport"/> class.
    /// </summary>
    /// <param name="socket">The connected UDP socket. It is disposed when the transport is closed.</param>
    internal PhilipsHueDatagramTransport(Socket socket)
    {
        this._socket = socket;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    public int GetReceiveLimit() => RECEIVE_LIMIT;

    /// <inheritdoc />
    public int GetSendLimit() => SEND_LIMIT;

    /// <inheritdoc />
    public int Receive(byte[] buf, int off, int len, int waitMillis) => Receive(buf.AsSpan(off, len), waitMillis);

    /// <inheritdoc />
    public int Receive(Span<byte> buffer, int waitMillis)
    {
        // Zero waits without a timeout, -1 tells the DTLS session that nothing came in time
        if (!_socket.Poll(waitMillis == 0 ? Timeout.InfiniteTimeSpan : TimeSpan.FromMilliseconds(waitMillis), SelectMode.SelectRead)) return -1;

        return _socket.Receive(buffer, SocketFlags.None);
    }

    /// <inheritdoc />
    public void Send(byte[] buf, int off, int len) => Send(buf.AsSpan(off, len));

    /// <inheritdoc />
    public void Send(ReadOnlySpan<byte> buffer) => _socket.Send(buffer, SocketFlags.None);

    /// <inheritdoc />
    public void Close() => _socket.Dispose();

    #endregion
}
