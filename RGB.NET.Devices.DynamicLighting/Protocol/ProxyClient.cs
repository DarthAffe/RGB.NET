using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace RGB.NET.Devices.DynamicLighting;

/// <summary>
/// Receives what the proxy reports without being asked.
/// </summary>
/// <remarks>
/// Called on the reading thread. It must not block.
/// </remarks>
internal interface IProxyClientHandler
{
    void OnDeviceAdded(ProxyClient client, ProxyDevice device);

    void OnDeviceRemoved(ProxyClient client, ProxyDevice device);

    /// <summary>
    /// Called when the owner or the availability of a device changed, with the device as it is now.
    /// </summary>
    void OnDeviceChanged(ProxyClient client, ProxyDevice device);

    /// <summary>
    /// Called for errors that answer no request.
    /// </summary>
    /// <remarks>
    /// A failed 'colors' is such an error.
    /// </remarks>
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
/// A request that is not answered in time, a failed write or a closed pipe close the client, which is reported once through the handler.
/// </remarks>
internal sealed class ProxyClient : IAsyncDisposable
{
    #region Constants

    private const int INITIAL_BUFFER_SIZE = 64 * 1024;

    #endregion

    #region Properties & Fields

    private int _isClosed;
    private volatile bool _isDisposing;

    private readonly ProxyPipe _pipe;
    private readonly IProxyClientHandler _handler;

    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _requestTimeout;
    private readonly TimeSpan _claimTimeout;
    private readonly SemaphoreSlim _requestLock = new(1, 1);
    private volatile PendingRequest? _pending;

    private readonly TaskCompletionSource _readCompleted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private volatile bool _isReading;

    private readonly Lock _devicesLock = new();
    private readonly Dictionary<int, ProxyDevice> _devices = [];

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
    /// <exception cref="IOException">The proxy is not running, did not accept the connection or refused the session.</exception>
    /// <exception cref="TimeoutException">The proxy did not answer in time.</exception>
    public static async Task<ProxyClient> ConnectAsync(string pipeName, string clientName, TimeSpan connectTimeout, TimeSpan requestTimeout, TimeSpan claimTimeout,
                                                      TimeProvider timeProvider, IProxyClientHandler handler, CancellationToken cancellationToken)
    {
        // Waiting for a busy pipe blocks
        ProxyPipe pipe = await Task.Run(() => ProxyPipe.Connect(pipeName, connectTimeout, requestTimeout, cancellationToken), cancellationToken).ConfigureAwait(false);

        ProxyClient client = new(pipe, requestTimeout, claimTimeout, timeProvider, handler);
        try
        {
            Thread reader = new(client.Read) { IsBackground = true, Name = "RGB.NET Dynamic Lighting" };
            reader.Start();
            client._isReading = true;

            ProxyMessage welcome = (await client.RequestAsync(ProxyProtocol.CreateHello(clientName), "hello", "welcome", requestTimeout, null, cancellationToken).ConfigureAwait(false))!;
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
    /// Gets the device with the specified handle as it is now.
    /// </summary>
    /// <param name="handle">The handle.</param>
    /// <returns>The device, <c>null</c> if the proxy does not have it (anymore).</returns>
    public ProxyDevice? GetDevice(int handle)
    {
        lock (_devicesLock)
            return _devices.GetValueOrDefault(handle);
    }

    /// <summary>
    /// Claims the specified device for this session.
    /// </summary>
    /// <remarks>
    /// The proxy answers once Windows handed the device over. That can take seconds.
    /// Requests are sent one after another, so the claim can wait for the ones before it. It is only sent if it is still wanted then.
    /// </remarks>
    /// <param name="device">The handle of the device.</param>
    /// <param name="isWanted">Asked right before the claim is sent whether it is still wanted.</param>
    /// <param name="cancellationToken">The token to cancel the request. Once it is sent, canceling it closes the connection.</param>
    /// <returns><c>true</c> if the device was claimed; <c>false</c> if the claim was not wanted anymore and not sent.</returns>
    /// <exception cref="DynamicLightingProxyException">The device is unknown or another client claimed it.</exception>
    public async Task<bool> ClaimAsync(int device, Func<bool> isWanted, CancellationToken cancellationToken)
    {
        ProxyMessage? reply = await RequestAsync(ProxyProtocol.CreateClaim(device), "claim", "claimed", _claimTimeout, isWanted, cancellationToken).ConfigureAwait(false);
        if (reply == null) return false;
        if (reply.Type != "claimed") throw CreateException(reply);

        return true;
    }

    /// <summary>
    /// Releases the specified device for Windows and other clients.
    /// </summary>
    /// <remarks>
    /// A device that is gone or is not claimed is fine.
    /// </remarks>
    /// <param name="device">The handle of the device.</param>
    /// <param name="cancellationToken">The token to cancel the request. Once it is sent, canceling it closes the connection.</param>
    public async Task ReleaseAsync(int device, CancellationToken cancellationToken)
    {
        ProxyMessage reply = (await RequestAsync(ProxyProtocol.CreateRelease(device), "release", "released", _requestTimeout, null, cancellationToken).ConfigureAwait(false))!;
        if ((reply.Type != "released") && (reply.Code is not ("unknownDevice" or "notClaimed"))) throw CreateException(reply);
    }

    // Returns null if the request is not wanted anymore once it is its turn
    private async Task<ProxyMessage?> RequestAsync(byte[] line, string request, string replyType, TimeSpan timeout, Func<bool>? isWanted, CancellationToken cancellationToken)
    {
        await _requestLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if ((isWanted != null) && !isWanted()) return null;

            PendingRequest pending = new(replyType);
            _pending = pending;

            // A close that happened before the request was set up would not fail it
            if (Volatile.Read(ref _isClosed) != 0) throw CreateClosedException();

            try
            {
                Send(line);
                return await pending.Reply.Task.WaitAsync(timeout, _timeProvider, cancellationToken).ConfigureAwait(false);
            }
            catch (TimeoutException ex)
            {
                // A late reply would be taken for the one of the next request
                Close(ex);
                throw new TimeoutException($"The Dynamic Lighting proxy did not answer the request '{request}' within {timeout}.", ex);
            }
            catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
            {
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
    /// Sends a complete line.
    /// </summary>
    /// <remarks>
    /// It is used for the 'colors' written by <see cref="ProxyProtocol.WriteColors"/>. It does not allocate.
    /// </remarks>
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
                    // The line end may be \r\n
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
            throw new InvalidDataException("The Dynamic Lighting proxy sent a message that is not valid.", ex);
        }

        PendingRequest? pending = _pending;
        switch (message.Type)
        {
            // The devices are there before the session starts, so no event is lost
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

            // A failed 'colors' has no reply to answer, all other errors answer the waiting request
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

            // Types of newer proxies are skipped, as the protocol asks for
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
    /// The proxy releases the devices of the session when it is closed.
    /// </remarks>
    public async ValueTask DisposeAsync()
    {
        _isDisposing = true;
        Close(new ObjectDisposedException(nameof(ProxyClient)));

        // The pipe can only go once nothing reads it anymore
        if (_isReading)
            await _readCompleted.Task.ConfigureAwait(false);

        _pipe.Dispose();
    }

    #endregion

    private sealed class PendingRequest(string replyType)
    {
        public string ReplyType { get; } = replyType;

        public TaskCompletionSource<ProxyMessage> Reply { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
