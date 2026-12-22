using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace RGB.NET.Devices.OpenRGB;

/// <summary>
/// Represents a connection to an OpenRGB server.
/// </summary>
/// <remarks>
/// A single task reads everything the server sends. Requests are sent one after another, since the protocol matches replies only by their packet id.
/// Writes are thread safe. A request that is not answered in time, a failed write or a closed connection close the client, which is reported once through the closed callback.
/// Canceling a request only stops the caller from waiting. The next request is sent once the canceled one is answered.
/// </remarks>
internal sealed class OpenRGBClient : IAsyncDisposable
{
    #region Properties & Fields

    private int _isClosed;
    private volatile bool _isDisposing;

    private readonly Stream _stream;
    private readonly Lock _writeLock = new();

    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _requestTimeout;
    private readonly SemaphoreSlim _requestLock = new(1, 1);
    private volatile PendingRequest? _pending;

    private readonly CancellationTokenSource _readCts = new();
    private Task? _readTask;

    private readonly Action<OpenRGBClient> _onDeviceListUpdated;
    private readonly Action<OpenRGBClient, Exception> _onClosed;

    /// <summary>
    /// Gets the protocol version both sides speak.
    /// </summary>
    public uint ProtocolVersion { get; private set; }

    /// <summary>
    /// Gets a bool indicating whether the connection is closed.
    /// </summary>
    public bool IsClosed => Volatile.Read(ref _isClosed) != 0;

    #endregion

    #region Constructors

    private OpenRGBClient(Stream stream, TimeSpan requestTimeout, TimeProvider timeProvider, Action<OpenRGBClient> onDeviceListUpdated, Action<OpenRGBClient, Exception> onClosed)
    {
        this._stream = stream;
        this._requestTimeout = requestTimeout;
        this._timeProvider = timeProvider;
        this._onDeviceListUpdated = onDeviceListUpdated;
        this._onClosed = onClosed;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Opens a TCP connection to an OpenRGB server.
    /// </summary>
    /// <param name="host">The host name or IP of the server.</param>
    /// <param name="port">The port of the server.</param>
    /// <param name="sendTimeout">The time a write may take.</param>
    /// <param name="cancellationToken">The token to cancel the connect.</param>
    /// <returns>The stream of the connection.</returns>
    private static async ValueTask<Stream> ConnectTcpAsync(string host, int port, TimeSpan sendTimeout, CancellationToken cancellationToken)
    {
        Socket socket = new(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        if (sendTimeout != Timeout.InfiniteTimeSpan)
            socket.SendTimeout = (int)Math.Ceiling(sendTimeout.TotalMilliseconds);

        try
        {
            await socket.ConnectAsync(host, port, cancellationToken).ConfigureAwait(false);
            return new NetworkStream(socket, true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Connects to an OpenRGB server, sets the name of the client and negotiates the protocol version.
    /// </summary>
    /// <param name="host">The host name or IP of the server.</param>
    /// <param name="port">The port of the server.</param>
    /// <param name="clientName">The name the client is shown with in OpenRGB.</param>
    /// <param name="connectTimeout">The time the connect may take.</param>
    /// <param name="requestTimeout">The time the server may take to answer a request.</param>
    /// <param name="timeProvider">The time provider used for the timeouts.</param>
    /// <param name="onDeviceListUpdated">Called on the reading thread when the server reports that its devices changed.</param>
    /// <param name="onClosed">Called once when the connection is closed by anything but <see cref="DisposeAsync"/>.</param>
    /// <param name="cancellationToken">The token to cancel the connect.</param>
    /// <returns>The connected client.</returns>
    /// <exception cref="SocketException">The server refused the connection or did not accept it in time.</exception>
    /// <exception cref="TimeoutException">The server did not answer in time.</exception>
    public static async Task<OpenRGBClient> ConnectAsync(string host, int port, string clientName, TimeSpan connectTimeout, TimeSpan requestTimeout,
                                                        TimeProvider timeProvider, Action<OpenRGBClient> onDeviceListUpdated, Action<OpenRGBClient, Exception> onClosed,
                                                        CancellationToken cancellationToken)
    {
        Stream stream;
        using (CancellationTokenSource timeout = new(connectTimeout, timeProvider))
        using (CancellationTokenSource connect = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token))
        {
            try
            {
                stream = await ConnectTcpAsync(host, port, requestTimeout, connect.Token).ConfigureAwait(false);
            }
            // Nothing accepting the connection counts as refused (Windows only refuses a closed port after seconds)
            catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
            {
                throw new SocketException((int)SocketError.TimedOut, $"The OpenRGB server at {host}:{port} did not accept the connection within {connectTimeout}.");
            }
        }

        OpenRGBClient client = new(stream, requestTimeout, timeProvider, onDeviceListUpdated, onClosed);
        try
        {
            client._readTask = Task.Run(client.ReadAsync, CancellationToken.None);

            client.Send(0, OpenRGBCommand.SetClientName, OpenRGBProtocol.CreateClientNameData(clientName));
            client.ProtocolVersion = await client.NegotiateProtocolVersionAsync(cancellationToken).ConfigureAwait(false);

            return client;
        }
        catch
        {
            await client.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private async Task<uint> NegotiateProtocolVersionAsync(CancellationToken cancellationToken)
    {
        try
        {
            byte[] reply = await RequestAsync(0, OpenRGBCommand.RequestProtocolVersion, OpenRGBProtocol.CreateUInt32Data(OpenRGBProtocol.MAX_PROTOCOL_VERSION), false, cancellationToken).ConfigureAwait(false);
            return Math.Min(OpenRGBProtocol.ReadUInt32Reply(reply), OpenRGBProtocol.MAX_PROTOCOL_VERSION);
        }
        // Servers of protocol version 0 do not answer it
        catch (TimeoutException)
        {
            return 0;
        }
    }

    /// <summary>
    /// Requests the number of controllers of the server.
    /// </summary>
    /// <param name="cancellationToken">The token to cancel the request.</param>
    /// <returns>The number of controllers.</returns>
    public async Task<int> GetControllerCountAsync(CancellationToken cancellationToken)
    {
        byte[] reply = await RequestAsync(0, OpenRGBCommand.RequestControllerCount, [], true, cancellationToken).ConfigureAwait(false);

        uint count = OpenRGBProtocol.ReadUInt32Reply(reply);
        if (count > ushort.MaxValue) throw new InvalidDataException($"The server reported {count} controllers.");

        return (int)count;
    }

    /// <summary>
    /// Requests the data of a controller.
    /// </summary>
    /// <param name="index">The index of the controller.</param>
    /// <param name="cancellationToken">The token to cancel the request.</param>
    /// <returns>The data of the reply, to be parsed with <see cref="OpenRGBControllerData.Parse"/> and the <see cref="ProtocolVersion"/>.</returns>
    public Task<byte[]> GetControllerDataAsync(int index, CancellationToken cancellationToken)
    {
        byte[] data = ProtocolVersion == 0 ? [] : OpenRGBProtocol.CreateUInt32Data(ProtocolVersion);
        return RequestAsync((uint)index, OpenRGBCommand.RequestControllerData, data, true, cancellationToken);
    }

    private async Task<byte[]> RequestAsync(uint deviceIndex, OpenRGBCommand command, byte[] data, bool closeOnTimeout, CancellationToken cancellationToken)
    {
        await _requestLock.WaitAsync(cancellationToken).ConfigureAwait(false);

        Task<byte[]> request = SendRequestAsync(deviceIndex, command, data, closeOnTimeout);
        try
        {
            return await request.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Nobody waits for it anymore, a failure closes the connection and is reported by that
            _ = request.ContinueWith(x => x.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            throw;
        }
    }

    // Holds the request lock until the reply arrived, so a late one is not taken for the one of the next request
    private async Task<byte[]> SendRequestAsync(uint deviceIndex, OpenRGBCommand command, byte[] data, bool closeOnTimeout)
    {
        try
        {
            PendingRequest pending = new(command);
            _pending = pending;

            // A close that happened before the request was set up would not fail it
            if (Volatile.Read(ref _isClosed) != 0) throw CreateClosedException();

            try
            {
                Send(deviceIndex, command, data);
                return await pending.Reply.Task.WaitAsync(_requestTimeout, _timeProvider).ConfigureAwait(false);
            }
            catch (TimeoutException ex)
            {
                // A late reply would be taken for the one of the next request
                if (closeOnTimeout)
                    Close(ex);

                throw new TimeoutException($"The OpenRGB server did not answer the request {command} within {_requestTimeout}.", ex);
            }
            finally
            {
                _pending = null;
            }
        }
        finally
        {
            _requestLock.Release();
        }
    }

    /// <summary>
    /// Sends a packet without waiting for an answer.
    /// </summary>
    /// <param name="deviceIndex">The index of the controller the packet is for.</param>
    /// <param name="command">The id of the packet.</param>
    /// <param name="data">The data of the packet.</param>
    /// <exception cref="IOException">The connection is closed or the write failed.</exception>
    public void Send(uint deviceIndex, OpenRGBCommand command, ReadOnlySpan<byte> data)
    {
        Span<byte> header = stackalloc byte[OpenRGBProtocol.HEADER_SIZE];
        OpenRGBProtocol.WriteHeader(header, deviceIndex, command, data.Length);

        lock (_writeLock)
        {
            Write(header);
            Write(data);
        }
    }

    /// <summary>
    /// Sends a complete packet including its header.
    /// </summary>
    /// <param name="packet">The packet.</param>
    /// <returns><c>true</c> if the packet was sent; <c>false</c> if the connection is closed.</returns>
    public bool TrySendPacket(ReadOnlySpan<byte> packet)
    {
        try
        {
            lock (_writeLock)
                Write(packet);

            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private void Write(ReadOnlySpan<byte> data)
    {
        if (Volatile.Read(ref _isClosed) != 0) throw CreateClosedException();

        try
        {
            _stream.Write(data);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            Close(ex);
            throw new IOException("Failed to write to the OpenRGB server.", ex);
        }
    }

    private async Task ReadAsync()
    {
        CancellationToken cancellationToken = _readCts.Token;
        byte[] header = new byte[OpenRGBProtocol.HEADER_SIZE];
        try
        {
            while (true)
            {
                await ReceiveAsync(header, cancellationToken).ConfigureAwait(false);
                OpenRGBProtocol.ReadHeader(header, out OpenRGBCommand command, out int size);

                byte[] data = size == 0 ? [] : new byte[size];
                await ReceiveAsync(data, cancellationToken).ConfigureAwait(false);

                if (command == OpenRGBCommand.DeviceListUpdated)
                {
                    try { _onDeviceListUpdated(this); }
                    catch { /* the handler only schedules work, it never stops reading */ }
                }
                else
                {
                    PendingRequest? pending = _pending;
                    if ((pending != null) && (pending.Command == command))
                        pending.Reply.TrySetResult(data);
                }
            }
        }
        catch (Exception ex)
        {
            Close(ex);
        }
    }

    private async ValueTask ReceiveAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        while (!buffer.IsEmpty)
        {
            int read = await _stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read == 0) throw new EndOfStreamException("The OpenRGB server closed the connection.");

            buffer = buffer[read..];
        }
    }

    private void Close(Exception reason)
    {
        if (Interlocked.Exchange(ref _isClosed, 1) != 0) return;

        _readCts.Cancel();
        try { _stream.Dispose(); }
        catch { /* it is closed anyway */ }

        _pending?.Reply.TrySetException(CreateClosedException(reason));

        if (!_isDisposing)
        {
            try { _onClosed(this, reason); }
            catch { /* reporting it is all that is left */ }
        }
    }

    /// <summary>
    /// Closes the connection, which is reported through the closed callback.
    /// </summary>
    /// <param name="reason">The reason the connection is closed.</param>
    public void Abort(Exception reason) => Close(reason);

    private static IOException CreateClosedException(Exception? reason = null) => new("The connection to the OpenRGB server is closed.", reason);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        _isDisposing = true;
        Close(new ObjectDisposedException(nameof(OpenRGBClient)));

        if (_readTask != null)
            await _readTask.ConfigureAwait(false);

        _readCts.Dispose();
    }

    #endregion

    private sealed class PendingRequest(OpenRGBCommand command)
    {
        public OpenRGBCommand Command { get; } = command;

        public TaskCompletionSource<byte[]> Reply { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
