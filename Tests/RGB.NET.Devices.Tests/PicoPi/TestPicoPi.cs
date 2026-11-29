using System;
using System.Collections.Generic;
using System.IO;
using RGB.NET.Devices.PicoPi;

namespace RGB.NET.Devices.Tests.PicoPi;

/// <summary>
/// A HID-stream answering the requests like the PicoPi firmware and recording everything written to it.
/// </summary>
internal sealed class TestPicoPiStream(byte[] id, int version, params (int ledCount, int pin)[] channels) : Stream
{
    #region Properties & Fields

    private readonly Queue<byte[]> _answers = new();

    public List<byte[]> Written { get; } = [];

    // a report that's too short, to test the answer check
    public bool AnswersTooShort { get; set; }

    public bool IsDisposed { get; private set; }

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    #endregion

    #region Methods

    public override void Write(byte[] buffer, int offset, int count)
    {
        byte[] report = buffer.AsSpan(offset, count).ToArray();
        Written.Add(report);

        // requests are two bytes, everything else is an update or a configuration
        if (count != 2) return;

        int channel = report[1] >> 4;
        byte[] answer = (report[1] & 0x0F) switch
        {
            0x0E => [0x00, .. id],
            0x0F => [0x00, (byte)version],
            0x01 => [0x00, (byte)channels.Length],
            0x0A => [0x00, (byte)channels[channel - 1].ledCount],
            0x0B => [0x00, (byte)channels[channel - 1].pin],
            _ => throw new InvalidOperationException($"Unknown request 0x{report[1]:X2}.")
        };

        _answers.Enqueue(AnswersTooShort ? [0x00] : answer);
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        if (!_answers.TryDequeue(out byte[] answer)) throw new TimeoutException();

        int length = Math.Min(answer.Length, count);
        answer.AsSpan(0, length).CopyTo(buffer.AsSpan(offset));
        return length;
    }

    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        IsDisposed = true;
        base.Dispose(disposing);
    }

    #endregion
}

/// <summary>
/// A bulk-endpoint recording everything written to it.
/// </summary>
internal sealed class TestPicoPiBulkEndpoint : IPicoPiBulkEndpoint
{
    #region Properties & Fields

    public List<byte[]> Written { get; } = [];

    public bool Fails { get; set; }

    public bool IsDisposed { get; private set; }

    #endregion

    #region Methods

    public void Write(ReadOnlySpan<byte> data)
    {
        if (Fails) throw new IOException("Test");

        Written.Add(data.ToArray());
    }

    public void Dispose() => IsDisposed = true;

    #endregion
}
