using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.IO;

#if RGBNET_PICOPI
namespace RGB.NET.Devices.PicoPi.Protocol;
#else
namespace RGB.NET.Devices.WS281X.Protocol;
#endif

/// <summary>
/// Represents the conversation with RGB.NET firmware.
/// </summary>
/// <remarks>
/// Requests are posted and their answers awaited later, so several can be on their way at once.
/// The firmware answers them in order, an answer of a request that was given up on is skipped.
/// It is not thread-safe, calls have to be made one after another.
/// </remarks>
internal sealed class FirmwareClient : IDisposable
{
    #region Constants

    // The time the other answers may take after a refused request
    private static readonly TimeSpan REFUSED_TIMEOUT = TimeSpan.FromMilliseconds(250);

    private static readonly byte[] VERSION_REQUEST = FirmwareProtocol.CreateRequest(FirmwareProtocol.TYPE_VERSION);
    private static readonly byte[] IDENTIFY_REQUEST = FirmwareProtocol.CreateRequest(FirmwareProtocol.TYPE_IDENTIFY);
    private static readonly byte[] SHOW_REQUEST = FirmwareProtocol.CreateRequest(FirmwareProtocol.TYPE_SHOW);

    #endregion

    #region Properties & Fields

    private readonly FirmwareTransport _transport;
    private readonly FrameDecoder _decoder = new();
    private readonly Queue<byte> _pending = new();
    private readonly byte[] _readBuffer = new byte[256];

    /// <summary>
    /// Gets or sets the time the firmware may take to answer all requests that are awaited.
    /// </summary>
    /// <remarks>
    /// Anything else it sends meanwhile does not extend it.
    /// </remarks>
    internal TimeSpan Timeout { get; set; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="FirmwareClient"/> class.
    /// </summary>
    /// <param name="transport">The transport to the firmware. It is owned by the client.</param>
    /// <param name="timeout">The time the firmware may take to answer all requests that are awaited, no matter how much else it sends.</param>
    internal FirmwareClient(FirmwareTransport transport, TimeSpan timeout)
    {
        this._transport = transport;
        this.Timeout = timeout;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Asks the firmware for the version of its protocol.
    /// </summary>
    /// <remarks>
    /// v1 firmware answers as well. Its prompt can also be part of something else, like a boot message, so it is only trusted if it is answered twice.
    /// </remarks>
    /// <returns>The version of the protocol, 1 for v1 firmware.</returns>
    /// <exception cref="TimeoutException">The firmware did not answer in time.</exception>
    /// <exception cref="IOException">The connection is gone or the firmware refused the request.</exception>
    internal int GetProtocolVersion()
    {
        FirmwareAnswer answer = RequestVersion();
        if (answer.Type != FirmwareProtocol.TYPE_VERSION)
            answer = RequestVersion();

        if (answer.Type != FirmwareProtocol.TYPE_VERSION) return 1;

        ThrowIfFailed(answer);
        return answer.Data.Length > 0 ? answer.Data[0] : throw new InvalidDataException("The firmware answered the version request without its version.");
    }

    private FirmwareAnswer RequestVersion()
    {
        _decoder.Reset();
        _pending.Clear();

        Post(VERSION_REQUEST);
        return Receive(Timeout, true);
    }

    /// <summary>
    /// Asks the firmware what it is and which channels it has.
    /// </summary>
    /// <returns>The identity of the firmware.</returns>
    /// <exception cref="TimeoutException">The firmware did not answer in time.</exception>
    /// <exception cref="IOException">The connection is gone, the firmware refused the request or its answer is not valid.</exception>
    internal FirmwareIdentity Identify()
    {
        if (_pending.Count > 0) throw new InvalidOperationException("The answers of the posted requests have to be awaited first.");

        Post(IDENTIFY_REQUEST);
        FirmwareAnswer answer = Receive(Timeout, false);
        ThrowIfFailed(answer);

        return FirmwareProtocol.ParseIdentity(answer.Data);
    }

    /// <summary>
    /// Sends the specified request without waiting for its answer, see <see cref="WaitForAnswers"/>.
    /// </summary>
    /// <param name="frame">The request.</param>
    /// <exception cref="TimeoutException">The request could not be written in time.</exception>
    /// <exception cref="IOException">The connection is gone.</exception>
    internal void Post(ReadOnlySpan<byte> frame)
    {
        _pending.Enqueue(frame[3]);
        _transport.Write(frame);
    }

    /// <summary>
    /// Posts a SHOW request.
    /// </summary>
    internal void PostShow() => Post(SHOW_REQUEST);

    /// <summary>
    /// Shows all LEDs of the specified channels black.
    /// </summary>
    /// <param name="channels">The channels the firmware reported.</param>
    /// <exception cref="TimeoutException">The firmware did not answer in time.</exception>
    /// <exception cref="IOException">The connection is gone or the firmware refused a request.</exception>
    internal void TurnOff(ImmutableArray<FirmwareChannel> channels)
    {
        for (int i = 0; i < channels.Length; i++)
            if (channels[i].LedCount > 0)
                Post(FirmwareProtocol.CreateSet(i, 0, channels[i].LedCount));

        PostShow();
        WaitForAnswers();
    }

    /// <summary>
    /// Waits for the answers of all posted requests.
    /// </summary>
    /// <remarks>
    /// If a byte got lost, the firmware refuses that request and takes the start of the next one for its end. The next one is never answered then,
    /// so the refusal is reported without waiting the whole <see cref="Timeout"/> for the rest.
    /// </remarks>
    /// <exception cref="TimeoutException">The firmware did not answer in time.</exception>
    /// <exception cref="FirmwareException">The firmware refused a request, it is the first one refused.</exception>
    /// <exception cref="IOException">The connection is gone.</exception>
    internal void WaitForAnswers()
    {
        FirmwareException? refused = null;
        while (_pending.Count > 0)
        {
            try
            {
                FirmwareAnswer answer = Receive(refused == null ? Timeout : REFUSED_TIMEOUT, false);
                if (answer.Status != FirmwareProtocol.STATUS_OK)
                    refused ??= new FirmwareException(answer.Type, answer.Status);
            }
            catch (TimeoutException) when (refused != null) { }
        }

        if (refused != null) throw refused;
    }

    private FirmwareAnswer Receive(TimeSpan timeout, bool acceptsV1Prompt)
    {
        long start = Stopwatch.GetTimestamp();
        try
        {
            while (true)
            {
                while (_decoder.TryTake(out FirmwareAnswer answer))
                    if (answer.Type == _pending.Peek())
                    {
                        _pending.Dequeue();
                        return answer;
                    }

                if (acceptsV1Prompt && _decoder.HasV1Prompt)
                {
                    _pending.Clear();
                    return new FirmwareAnswer(FirmwareProtocol.V1_PROMPT, FirmwareProtocol.STATUS_OK, []);
                }

                if (Stopwatch.GetElapsedTime(start) > timeout) throw new TimeoutException("The firmware did not answer in time.");

                // A single read can time out earlier
                try
                {
                    int read = _transport.Read(_readBuffer);
                    _decoder.Feed(_readBuffer.AsSpan(0, read));
                }
                catch (TimeoutException) when (Stopwatch.GetElapsedTime(start) < timeout) { }
            }
        }
        catch
        {
            // What is still on its way cannot be matched to its request anymore
            _pending.Clear();
            _decoder.Reset();
            throw;
        }
    }

    private static void ThrowIfFailed(FirmwareAnswer answer)
    {
        if (answer.Status != FirmwareProtocol.STATUS_OK)
            throw new FirmwareException(answer.Type, answer.Status);
    }

    /// <inheritdoc />
    public void Dispose() => _transport.Dispose();

    #endregion
}

/// <inheritdoc />
/// <summary>
/// Represents the error thrown if RGB.NET firmware refused a request.
/// </summary>
internal sealed class FirmwareException : IOException
{
    #region Properties & Fields

    /// <summary>
    /// Gets the type of the refused request.
    /// </summary>
    internal byte Type { get; }

    /// <summary>
    /// Gets the status the firmware answered with.
    /// </summary>
    internal byte Status { get; }

    #endregion

    #region Constructors

    internal FirmwareException(byte type, byte status)
        : base($"The firmware refused the request 0x{type:X2}. (ErrorCode: 0x{status:X2}, {GetStatusName(status)})")
    {
        this.Type = type;
        this.Status = status;
    }

    #endregion

    #region Methods

    private static string GetStatusName(byte status)
        => status switch
        {
            FirmwareProtocol.STATUS_BAD_CRC => "bad CRC",
            FirmwareProtocol.STATUS_BAD_LENGTH => "bad length",
            FirmwareProtocol.STATUS_UNKNOWN_TYPE => "unknown request",
            FirmwareProtocol.STATUS_BAD_CHANNEL => "bad channel",
            FirmwareProtocol.STATUS_OUT_OF_RANGE => "out of range",
            FirmwareProtocol.STATUS_BAD_PIN => "bad pin",
            FirmwareProtocol.STATUS_UNSUPPORTED => "unsupported",
            FirmwareProtocol.STATUS_FAILED => "failed",
            _ => "unknown status"
        };

    #endregion
}
