using System;
using System.Collections.Generic;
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
/// It's not thread-safe, calls have to be made one after another.
/// </remarks>
internal sealed class FirmwareClient : IDisposable
{
    #region Constants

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
    /// Gets or sets the time the firmware may take to answer all requests that are awaited, no matter how much else it sends.
    /// </summary>
    internal TimeSpan Timeout { get; set; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="FirmwareClient"/> class.
    /// </summary>
    /// <param name="transport">The transport to the firmware. It's owned by the client.</param>
    /// <param name="timeout">The time the firmware may take to answer all requests that are awaited, no matter how much else it sends.</param>
    internal FirmwareClient(FirmwareTransport transport, TimeSpan timeout)
    {
        this._transport = transport;
        this.Timeout = timeout;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Asks the firmware for the version of its protocol. v1 firmware answers as well.
    /// </summary>
    /// <returns>The version of the protocol, 1 for v1 firmware.</returns>
    /// <exception cref="TimeoutException">The firmware didn't answer in time.</exception>
    /// <exception cref="IOException">The connection is gone or the firmware refused the request.</exception>
    internal int GetProtocolVersion()
    {
        _decoder.Reset();
        _pending.Clear();

        Post(VERSION_REQUEST);
        FirmwareAnswer answer = Receive(true);

        // only v1 answers with its prompt
        if (answer.Type != FirmwareProtocol.TYPE_VERSION) return 1;

        ThrowIfFailed(answer);
        return answer.Data.Length > 0 ? answer.Data[0] : throw new InvalidDataException("The firmware answered the version request without its version.");
    }

    /// <summary>
    /// Asks the firmware what it is and which channels it has.
    /// </summary>
    /// <returns>The identity of the firmware.</returns>
    /// <exception cref="TimeoutException">The firmware didn't answer in time.</exception>
    /// <exception cref="IOException">The connection is gone, the firmware refused the request or its answer isn't valid.</exception>
    internal FirmwareIdentity Identify()
    {
        if (_pending.Count > 0) throw new InvalidOperationException("The answers of the posted requests have to be awaited first.");

        Post(IDENTIFY_REQUEST);
        FirmwareAnswer answer = Receive(false);
        ThrowIfFailed(answer);

        return FirmwareProtocol.ParseIdentity(answer.Data);
    }

    /// <summary>
    /// Sends the specified request without waiting for its answer, see <see cref="WaitForAnswers"/>.
    /// </summary>
    /// <param name="frame">The request.</param>
    /// <exception cref="TimeoutException">The request couldn't be written in time.</exception>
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
    /// Waits for the answers of all posted requests.
    /// </summary>
    /// <exception cref="TimeoutException">The firmware didn't answer in time.</exception>
    /// <exception cref="FirmwareException">The firmware refused a request, it's the first one refused.</exception>
    /// <exception cref="IOException">The connection is gone.</exception>
    internal void WaitForAnswers()
    {
        FirmwareException? refused = null;
        while (_pending.Count > 0)
        {
            FirmwareAnswer answer = Receive(false);
            if (answer.Status != FirmwareProtocol.STATUS_OK)
                refused ??= new FirmwareException(answer.Type, answer.Status);
        }

        if (refused != null) throw refused;
    }

    // takes the answer of the oldest posted request
    private FirmwareAnswer Receive(bool acceptsV1Prompt)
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

                // a device that keeps sending something else doesn't hold the caller up
                if (Stopwatch.GetElapsedTime(start) > Timeout) throw new TimeoutException("The firmware didn't answer in time.");

                int read = _transport.Read(_readBuffer);
                _decoder.Feed(_readBuffer.AsSpan(0, read));
            }
        }
        catch
        {
            // what's still on its way can't be matched to its request anymore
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
        : base($"The firmware refused the request 0x{type:X2} with the status 0x{status:X2} ({GetStatusName(status)}).")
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
