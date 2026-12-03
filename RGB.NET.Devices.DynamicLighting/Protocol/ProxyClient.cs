using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace RGB.NET.Devices.DynamicLighting;

/// <summary>
/// Receives what the proxy reports without being asked. Called on the reading thread, so it mustn't block.
/// </summary>
internal interface IProxyClientHandler
{
    void OnDeviceAdded(ProxyClient client, ProxyDevice device);

    void OnDeviceRemoved(ProxyClient client, ProxyDevice device);

    /// <summary>
    /// Called when the owner or the availability of a device changed, with the device as it's now.
    /// </summary>
    void OnDeviceChanged(ProxyClient client, ProxyDevice device);

    /// <summary>
    /// Called for errors that answer no request, like a failed 'colors'.
    /// </summary>
    void OnError(ProxyClient client, ProxyMessage error);

    /// <summary>
    /// Called once when the connection is closed by anything but <see cref="ProxyClient.DisposeAsync"/>.
    /// </summary>
    void OnClosed(ProxyClient client, Exception reason);
}

/// <summary>
/// Represents a session with the Dynamic Lighting proxy.
/// </summary>
/// <remarks>
/// A thread of its own reads everything the proxy sends. Requests are sent one after another, the proxy answers them in order.
/// A request that isn't answered in time, a failed write or a closed pipe close the client, which is reported once through the handler.
/// </remarks>
internal sealed class ProxyClient : IAsyncDisposable
{
    #region Constants

    private const int INITIAL_BUFFER_SIZE = 64 * 1024;

    #endregion

    #region Properties & Fields

    private readonly ProxyPipe _pipe;
    private readonly TimeSpan _requestTimeout;
    private readonly TimeSpan _claimTimeout;
    private readonly TimeProvider _timeProvider;
    private readonly IProxyClientHandler _handler;
    private readonly SemaphoreSlim _requestLock = new(1, 1);
    private readonly TaskCompletionSource _readCompleted = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // by handle, changed by the reading thread in the order the proxy reports it, the devices themselves are never changed
    private readonly Lock _devicesLock = new();
    private readonly Dictionary<int, ProxyDevice> _devices = [];

    private volatile PendingRequest? _pending;
    private int _isClosed;
    private volatile bool _isReading;
    private volatile bool _isDisposing;

    /// <summary>
    /// Gets the version of the proxy.
    /// </summary>
    public string ProxyVersion { get; private set; } = "";

    #endregion

    #region Constructors

    private ProxyClient(ProxyPipe pipe, TimeSpan requestTimeout, TimeSpan claimTimeout, TimeProvider timeProvider, IProxyClientHandler handler)
    {
        this._pipe = pipe;
        this._requestTimeout = requestTimeout;
        this._claimTimeout = claimTimeout;
        this._timeProvider = timeProvider;
        this._handler = handler;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Connects to the proxy and starts the session.
    /// </summary>
    /// <param name="pipeName">The name of the pipe of the proxy.</param>
    /// <param name="clientName">The name the client is shown with.</param>
    /// <param name="connectTimeout">The time to wait while the proxy is busy accepting other clients.</param>
    /// <param name="requestTimeout">The time the proxy may take to answer a request or to take a write.</param>
    /// <param name="claimTimeout">The time the proxy may take to answer a claim, it waits for Windows to hand the device over.</param>
    /// <param name="timeProvider">The time provider used for the timeouts of the requests.</param>
    /// <param name="handler">The handler of what the proxy reports.</param>
    /// <param name="cancellationToken">The token to cancel the connect.</param>
    /// <returns>The connected client.</returns>
    /// <exception cref="IOException">The proxy isn't running, didn't accept the connection or refused the session.</exception>
    /// <exception cref="TimeoutException">The proxy didn't answer in time.</exception>
    public static async Task<ProxyClient> ConnectAsync(string pipeName, string clientName, TimeSpan connectTimeout, TimeSpan requestTimeout, TimeSpan claimTimeout,
                                                      TimeProvider timeProvider, IProxyClientHandler handler, CancellationToken cancellationToken)
    {
        // waiting for a busy pipe blocks
        ProxyPipe pipe = await Task.Run(() => ProxyPipe.Connect(pipeName, connectTimeout, requestTimeout, cancellationToken), cancellationToken).ConfigureAwait(false);

        ProxyClient client = new(pipe, requestTimeout, claimTimeout, timeProvider, handler);
        try
        {
            Thread reader = new(client.Read) { IsBackground = true, Name = "RGB.NET Dynamic Lighting" };
            reader.Start();
            client._isReading = true;

            ProxyMessage welcome = await client.RequestAsync(ProxyProtocol.CreateHello(clientName), "hello", "welcome", requestTimeout, cancellationToken).ConfigureAwait(false);
            if (welcome.Type != "welcome") throw CreateException(welcome);

            client.ProxyVersion = welcome.Proxy;
            return client;
        }
        catch
        {
            await client.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// Gets the devices of the proxy as they are now.
    /// </summary>
    /// <returns>The devices.</returns>
    public ProxyDevice[] GetDevices()
    {
        lock (_devicesLock)
            return [.. _devices.Values];
    }

    /// <summary>
    /// Gets the device with the specified handle as it's now.
    /// </summary>
    /// <param name="handle">The handle.</param>
    /// <returns>The device, <c>null</c> if the proxy doesn't have it (anymore).</returns>
    public ProxyDevice? GetDevice(int handle)
    {
        lock (_devicesLock)
            return _devices.GetValueOrDefault(handle);
    }

    /// <summary>
    /// Claims the specified device for this session. The proxy answers once Windows handed the device over, which can take seconds.
    /// </summary>
    /// <param name="device">The handle of the device.</param>
    /// <param name="cancellationToken">The token to cancel the request. Once it's sent, canceling it closes the connection.</param>
    /// <exception cref="DynamicLightingProxyException">The device is unknown or another client claimed it.</exception>
    public async Task ClaimAsync(int device, CancellationToken cancellationToken)
    {
        ProxyMessage reply = await RequestAsync(ProxyProtocol.CreateClaim(device), "claim", "claimed", _claimTimeout, cancellationToken).ConfigureAwait(false);
        if (reply.Type != "claimed") throw CreateException(reply);
    }

    /// <summary>
    /// Releases the specified device, so Windows or other clients can use it. A device that's gone or isn't claimed is fine.
    /// </summary>
    /// <param name="device">The handle of the device.</param>
    /// <param name="cancellationToken">The token to cancel the request. Once it's sent, canceling it closes the connection.</param>
    public async Task ReleaseAsync(int device, CancellationToken cancellationToken)
    {
        ProxyMessage reply = await RequestAsync(ProxyProtocol.CreateRelease(device), "release", "released", _requestTimeout, cancellationToken).ConfigureAwait(false);
        if ((reply.Type != "released") && (reply.Code is not ("unknownDevice" or "notClaimed"))) throw CreateException(reply);
    }

    private async Task<ProxyMessage> RequestAsync(byte[] line, string request, string replyType, TimeSpan timeout, CancellationToken cancellationToken)
    {
        await _requestLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            PendingRequest pending = new(replyType);
            _pending = pending;

            // a close that happened before the request was set up wouldn't fail it
            if (Volatile.Read(ref _isClosed) != 0) throw CreateClosedException();

            try
            {
                Send(line);
                return await pending.Reply.Task.WaitAsync(timeout, _timeProvider, cancellationToken).ConfigureAwait(false);
            }
            catch (TimeoutException ex)
            {
                // a late reply would be taken for the one of the next request
                Close(ex);
                throw new TimeoutException($"The Dynamic Lighting proxy didn't answer the request '{request}' within {timeout}.", ex);
            }
            catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
            {
                // the request was sent, so it's the same as for a timeout
                Close(ex);
                throw;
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
    /// Sends a complete line, like the 'colors' written by <see cref="ProxyProtocol.WriteColors"/>. It doesn't allocate.
    /// </summary>
    /// <param name="line">The line including its line end.</param>
    /// <exception cref="IOException">The connection is closed or the write failed.</exception>
    public void Send(ReadOnlySpan<byte> line)
    {
        if (Volatile.Read(ref _isClosed) != 0) throw CreateClosedException();

        try
        {
            _pipe.Write(line);
        }
        catch (IOException ex)
        {
            Close(ex);
            throw;
        }
    }

    private void Read()
    {
        try
        {
            byte[] buffer = new byte[INITIAL_BUFFER_SIZE];
            int start = 0;
            int end = 0;
            while (true)
            {
                int lineEnd = buffer.AsSpan(start, end - start).IndexOf((byte)'\n');
                if (lineEnd >= 0)
                {
                    Handle(buffer.AsSpan(start, lineEnd));
                    start += lineEnd + 1;
                    continue;
                }

                if (start > 0)
                {
                    buffer.AsSpan(start, end - start).CopyTo(buffer);
                    end -= start;
                    start = 0;
                }

                if (end == buffer.Length)
                {
                    // the line end may be \r\n
                    if (buffer.Length >= (ProxyProtocol.MAX_LINE_LENGTH + 2)) throw new InvalidDataException("The Dynamic Lighting proxy sent a line longer than 1 MiB.");
                    Array.Resize(ref buffer, Math.Min(buffer.Length * 2, ProxyProtocol.MAX_LINE_LENGTH + 2));
                }

                int read = _pipe.Read(buffer.AsSpan(end));
                if (read == 0) throw new EndOfStreamException("The Dynamic Lighting proxy closed the connection.");

                end += read;
            }
        }
        catch (Exception ex)
        {
            Close(ex);
        }
        finally
        {
            _readCompleted.TrySetResult();
        }
    }

    private void Handle(ReadOnlySpan<byte> line)
    {
        if (line.EndsWith("\r"u8))
            line = line[..^1];

        if (line.IsEmpty) return;

        ProxyMessage message;
        try
        {
            message = JsonSerializer.Deserialize(line, ProxyJsonContext.Default.ProxyMessage)
                   ?? throw new InvalidDataException("The Dynamic Lighting proxy sent 'null' instead of a message.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("The Dynamic Lighting proxy sent a message that isn't valid.", ex);
        }

        PendingRequest? pending = _pending;
        switch (message.Type)
        {
            // the devices are there before the session starts, so no event before it is lost
            case "welcome":
                lock (_devicesLock)
                    foreach (ProxyDevice device in message.Devices)
                        _devices[device.Device] = device;

                if (pending?.ReplyType == message.Type)
                    pending.Reply.TrySetResult(message);
                break;

            case "claimed" or "released":
                if (pending?.ReplyType == message.Type)
                    pending.Reply.TrySetResult(message);
                break;

            // a failed 'colors' has no reply to answer, all other errors answer the request that is waiting
            case "error" when (message.Request != "colors") && (pending != null):
                pending.Reply.TrySetResult(message);
                break;

            case "error":
                Notify(() => _handler.OnError(this, message));
                break;

            case "deviceAdded":
                lock (_devicesLock)
                    _devices[message.Device] = message;

                Notify(() => _handler.OnDeviceAdded(this, message));
                break;

            case "deviceRemoved":
                ProxyDevice? removed;
                lock (_devicesLock)
                    _devices.Remove(message.Device, out removed);

                if (removed != null)
                    Notify(() => _handler.OnDeviceRemoved(this, removed));
                break;

            case "deviceChanged":
                ProxyDevice? changed = null;
                lock (_devicesLock)
                    if (_devices.TryGetValue(message.Device, out ProxyDevice? known))
                        _devices[message.Device] = changed = known.With(message.Available, message.Owner);

                if (changed != null)
                    Notify(() => _handler.OnDeviceChanged(this, changed));
                break;

            // types of newer proxies are skipped, like the protocol asks for
        }
    }

    private static void Notify(Action notify)
    {
        try { notify(); }
        catch { /* the handler only schedules work, it never stops reading */ }
    }

    private void Close(Exception reason)
    {
        if (Interlocked.Exchange(ref _isClosed, 1) != 0) return;

        _pipe.Cancel();
        _pending?.Reply.TrySetException(CreateClosedException(reason));

        if (!_isDisposing)
            Notify(() => _handler.OnClosed(this, reason));
    }

    private static DynamicLightingProxyException CreateException(ProxyMessage reply)
        => new(reply.Type == "error" ? reply.Code : reply.Type, reply.Message, reply.Owner?.Client);

    private static IOException CreateClosedException(Exception? reason = null) => new("The connection to the Dynamic Lighting proxy is closed.", reason);

    /// <inheritdoc />
    /// <remarks>
    /// The proxy releases the devices of the session when it's closed.
    /// </remarks>
    public async ValueTask DisposeAsync()
    {
        _isDisposing = true;
        Close(new ObjectDisposedException(nameof(ProxyClient)));

        // the pipe can only go once nothing reads it anymore
        if (_isReading)
            await _readCompleted.Task.ConfigureAwait(false);

        _pipe.Dispose();
    }

    #endregion

    #region Types

    private sealed class PendingRequest(string replyType)
    {
        public string ReplyType { get; } = replyType;

        public TaskCompletionSource<ProxyMessage> Reply { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    #endregion
}
