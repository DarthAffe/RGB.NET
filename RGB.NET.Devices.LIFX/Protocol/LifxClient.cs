using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace RGB.NET.Devices.LIFX;

/// <summary>
/// Represents the UDP socket the provider asks LIFX-devices with.
/// </summary>
/// <remarks>
/// A single task reads every answer. Answers are matched to their request by the source of the provider, the sequence number and, for requests to one device, its serial number.
/// UDP packets get lost, so a request is sent again until it is answered or its time is up.
/// </remarks>
internal sealed class LifxClient : IAsyncDisposable
{
    #region Constants

    // Without it Windows fails the next receive once a device that is gone answered with ICMP port unreachable
    private const int SIO_UDP_CONNRESET = unchecked((int)0x9800000C);

    // The largest message the provider reads is a StateDeviceChain of 918 bytes
    private const int RECEIVE_BUFFER_SIZE = 2048;

    private const int SENDS_PER_REQUEST = 4;
    private static readonly TimeSpan MIN_RESEND_INTERVAL = TimeSpan.FromMilliseconds(50);

    #endregion

    #region Properties & Fields

    private readonly Socket _socket;
    private readonly uint _source;

    private readonly ConcurrentDictionary<byte, PendingRequest> _pending = new();
    private int _sequence;

    private readonly CancellationTokenSource _readCts = new();
    private readonly Task _readTask;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="LifxClient"/> class.
    /// </summary>
    /// <param name="source">The source identifying the provider, answers carry it.</param>
    /// <exception cref="SocketException">The socket could not be opened.</exception>
    internal LifxClient(uint source)
    {
        this._source = source;

        _socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { EnableBroadcast = true };
        try
        {
            if (OperatingSystem.IsWindows())
                _socket.IOControl(SIO_UDP_CONNRESET, [0, 0, 0, 0], null);

            _socket.Bind(new IPEndPoint(IPAddress.Any, 0));
        }
        catch
        {
            _socket.Dispose();
            throw;
        }

        _readTask = Task.Run(ReadAsync, CancellationToken.None);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Sends a request and waits for its answer.
    /// </summary>
    /// <param name="endPoint">The endpoint of the device.</param>
    /// <param name="request">The request, created with the source of this client. Its sequence number is set here.</param>
    /// <param name="target">The device the request is for, all devices to accept the answer of any.</param>
    /// <param name="answers">The types of messages that answer the request.</param>
    /// <param name="timeout">The time the device may take to answer.</param>
    /// <param name="cancellationToken">The token to cancel the request.</param>
    /// <returns>The answer; a <see cref="LifxMessageType.StateUnhandled"/> if the device does not support the request; <c>null</c> if it did not answer in time.</returns>
    /// <exception cref="SocketException">The request could not be sent.</exception>
    internal async Task<LifxReply?> RequestAsync(IPEndPoint endPoint, byte[] request, LifxSerial target, LifxMessageType[] answers, TimeSpan timeout, CancellationToken cancellationToken)
    {
        (byte sequence, PendingRequest pending) = Register(request, target, answers, false);
        try
        {
            TimeSpan interval = TimeSpan.FromTicks(Math.Max(MIN_RESEND_INTERVAL.Ticks, timeout.Ticks / SENDS_PER_REQUEST));
            long start = Stopwatch.GetTimestamp();
            while (true)
            {
                _socket.SendTo(request, SocketFlags.None, endPoint);

                TimeSpan remaining = timeout - Stopwatch.GetElapsedTime(start);
                if (remaining <= TimeSpan.Zero) return null;

                try
                {
                    return await pending.Answer.Task.WaitAsync(remaining < interval ? remaining : interval, cancellationToken).ConfigureAwait(false);
                }
                catch (TimeoutException) when (Stopwatch.GetElapsedTime(start) < timeout) { }
                catch (TimeoutException)
                {
                    return null;
                }
            }
        }
        finally
        {
            _pending.TryRemove(new KeyValuePair<byte, PendingRequest>(sequence, pending));
        }
    }

    /// <summary>
    /// Sends a request for all devices and collects the answers for the specified time.
    /// </summary>
    /// <remarks>
    /// The request is sent several times, a device answering more than once is in the answers more than once.
    /// </remarks>
    /// <param name="endPoint">The endpoint, usually a broadcast address.</param>
    /// <param name="request">The request for all devices, created with the source of this client. Its sequence number is set here.</param>
    /// <param name="answer">The type of messages that answer the request.</param>
    /// <param name="duration">The time the answers are collected.</param>
    /// <param name="cancellationToken">The token to cancel the request.</param>
    /// <returns>The answers.</returns>
    /// <exception cref="SocketException">The request could not be sent.</exception>
    internal async Task<LifxReply[]> CollectAsync(IPEndPoint endPoint, byte[] request, LifxMessageType answer, TimeSpan duration, CancellationToken cancellationToken)
    {
        (byte sequence, PendingRequest pending) = Register(request, default, [answer], true);
        try
        {
            TimeSpan interval = duration / SENDS_PER_REQUEST;
            for (int i = 0; i < SENDS_PER_REQUEST; i++)
            {
                _socket.SendTo(request, SocketFlags.None, endPoint);
                await Task.Delay(interval, cancellationToken).ConfigureAwait(false);
            }

            return pending.GetAnswers();
        }
        finally
        {
            _pending.TryRemove(new KeyValuePair<byte, PendingRequest>(sequence, pending));
        }
    }

    private (byte Sequence, PendingRequest Pending) Register(byte[] request, LifxSerial target, LifxMessageType[] answers, bool collectsAll)
    {
        PendingRequest pending = new(target, answers, collectsAll);

        // A request still waiting with the same sequence number is 256 requests old
        byte sequence = (byte)Interlocked.Increment(ref _sequence);
        _pending[sequence] = pending;

        request[LifxPacket.SEQUENCE_OFFSET] = sequence;
        return (sequence, pending);
    }

    private async Task ReadAsync()
    {
        CancellationToken cancellationToken = _readCts.Token;
        byte[] buffer = new byte[RECEIVE_BUFFER_SIZE];
        IPEndPoint any = new(IPAddress.Any, 0);

        while (!cancellationToken.IsCancellationRequested)
        {
            SocketReceiveFromResult result;
            try
            {
                result = await _socket.ReceiveFromAsync(buffer, SocketFlags.None, any, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
            catch (SocketException)
            {
                // A datagram that does not fit or an error of a single packet, the socket is still usable
                continue;
            }

            Dispatch(buffer.AsSpan(0, result.ReceivedBytes), (IPEndPoint)result.RemoteEndPoint);
        }
    }

    private void Dispatch(ReadOnlySpan<byte> data, IPEndPoint remoteEndPoint)
    {
        if (!LifxPacket.TryReadHeader(data, out LifxHeader header) || (header.Source != _source)) return;
        if (!_pending.TryGetValue(header.Sequence, out PendingRequest? pending)) return;
        if (!pending.Target.IsAll && (pending.Target != header.Target)) return;
        if ((header.Type != LifxMessageType.StateUnhandled) && (Array.IndexOf(pending.Answers, header.Type) < 0)) return;

        pending.Add(new LifxReply(header, data[LifxPacket.HEADER_SIZE..header.Size].ToArray(), remoteEndPoint));
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _readCts.CancelAsync().ConfigureAwait(false);
        _socket.Dispose();

        await _readTask.ConfigureAwait(false);
        _readCts.Dispose();
    }

    #endregion

    private sealed class PendingRequest(LifxSerial target, LifxMessageType[] answers, bool collectsAll)
    {
        private readonly List<LifxReply>? _answers = collectsAll ? [] : null;

        public LifxSerial Target { get; } = target;

        public LifxMessageType[] Answers { get; } = answers;

        public TaskCompletionSource<LifxReply> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Add(LifxReply reply)
        {
            if (_answers == null)
            {
                Answer.TrySetResult(reply);
                return;
            }

            lock (_answers)
                _answers.Add(reply);
        }

        public LifxReply[] GetAnswers()
        {
            if (_answers == null) return [];

            lock (_answers)
                return [.. _answers];
        }
    }
}

/// <summary>
/// Represents an answer of a LIFX-device.
/// </summary>
/// <param name="Header">The header of the message.</param>
/// <param name="Payload">The payload of the message.</param>
/// <param name="RemoteEndPoint">The endpoint the message came from.</param>
internal sealed record LifxReply(LifxHeader Header, byte[] Payload, IPEndPoint RemoteEndPoint);
