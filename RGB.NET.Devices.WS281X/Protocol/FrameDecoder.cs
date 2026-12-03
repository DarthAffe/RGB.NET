using System;
using System.Buffers.Binary;
using System.Collections.Generic;

#if RGBNET_PICOPI
namespace RGB.NET.Devices.PicoPi.Protocol;
#else
namespace RGB.NET.Devices.WS281X.Protocol;
#endif

/// <summary>
/// Represents the decoder finding the answers in the bytes RGB.NET firmware sends.
/// </summary>
/// <remarks>
/// Bytes between frames are skipped. A SYNC that doesn't start a valid frame is dropped, the search goes on with the byte after it.
/// </remarks>
internal sealed class FrameDecoder
{
    #region Properties & Fields

    // the firmware never answers with more, a longer frame is noise starting with a SYNC
    private readonly byte[] _frame = new byte[FirmwareProtocol.MAX_RESPONSE_SIZE];
    private int _count;

    private readonly Queue<FirmwareAnswer> _answers = new();

    /// <summary>
    /// Gets a value indicating whether the prompt of v1 firmware was received between frames since the last <see cref="Reset"/>.
    /// </summary>
    internal bool HasV1Prompt { get; private set; }

    #endregion

    #region Methods

    /// <summary>
    /// Feeds the specified received bytes to the decoder.
    /// </summary>
    internal void Feed(ReadOnlySpan<byte> data)
    {
        foreach (byte value in data)
            Feed(value);
    }

    private void Feed(byte value)
    {
        if (_count == 0)
        {
            if (value == FirmwareProtocol.SYNC)
                _frame[_count++] = value;
            else if (value == FirmwareProtocol.V1_PROMPT)
                HasV1Prompt = true;

            return;
        }

        _frame[_count++] = value;
        if (_count < FirmwareProtocol.HEADER_SIZE) return;

        // every answer has at least its status
        int length = BinaryPrimitives.ReadUInt16LittleEndian(_frame.AsSpan(1));
        int size = FirmwareProtocol.GetFrameSize(length);
        if ((length == 0) || (size > _frame.Length))
        {
            Resync();
            return;
        }

        if (_count < size) return;

        if (FirmwareProtocol.Crc8(_frame.AsSpan(1, size - 2)) != _frame[size - 1])
        {
            Resync();
            return;
        }

        _answers.Enqueue(new FirmwareAnswer(_frame[3], _frame[4], _frame.AsSpan(FirmwareProtocol.HEADER_SIZE + 1, length - 1).ToArray()));
        _count = 0;
    }

    // the SYNC didn't start a frame, the bytes after it might start the next one
    private void Resync()
    {
        byte[] pending = _frame.AsSpan(1, _count - 1).ToArray();
        _count = 0;
        Feed(pending);
    }

    /// <summary>
    /// Takes the next answer that was decoded.
    /// </summary>
    /// <param name="answer">The answer.</param>
    /// <returns><c>true</c> if there was one; otherwise, <c>false</c>.</returns>
    internal bool TryTake(out FirmwareAnswer answer) => _answers.TryDequeue(out answer);

    /// <summary>
    /// Drops everything received so far.
    /// </summary>
    internal void Reset()
    {
        _count = 0;
        _answers.Clear();
        HasV1Prompt = false;
    }

    #endregion
}

/// <summary>
/// Represents an answer of RGB.NET firmware.
/// </summary>
/// <param name="Type">The type of the request it answers.</param>
/// <param name="Status">The status.</param>
/// <param name="Data">The data after the status.</param>
internal readonly record struct FirmwareAnswer(byte Type, byte Status, byte[] Data);
