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
/// A Pico running the PicoPi firmware, answering on its HID-interface and recording the colors it shows.
/// </summary>
internal sealed class TestPico : ScriptedHidDevice
{
    #region Constants

    private const int REPORT_LENGTH = 65;
    private const int HID_HEADER_LENGTH = 4;

    #endregion

    #region Properties & Fields

    private readonly byte[] _id;
    private readonly List<(int Channel, byte[] Colors)> _shows = [];
    private byte[][] _leds;

    /// <summary>
    /// Gets or sets the LED count and pin of every channel, as configured in the firmware.
    /// </summary>
    public (int ledCount, int pin)[] Channels
    {
        get => Read(() => field);
        set => Read(() => field = value);
    }

    /// <summary>
    /// Gets the colors of a channel every time they were shown.
    /// </summary>
    public (int Channel, byte[] Colors)[] Shows => Read(() => _shows.ToArray());

    #endregion

    #region Constructors

    public TestPico(string path, byte[] id, params (int ledCount, int pin)[] channels)
        : base(PicoPiDeviceDefinitions.VENDOR_ID, PicoPiDeviceDefinitions.HID_BULK_CONTROLLER_PID, path, REPORT_LENGTH)
    {
        this._id = id;
        this.Channels = channels;
        this._leds = [];
    }

    #endregion

    #region Methods

    protected override void Receive(byte[] report, Queue<byte[]> answers)
    {
        (int ledCount, int pin)[] channels = Channels;
        if (_leds.Length != channels.Length)
            _leds = Array.ConvertAll(channels, x => new byte[x.ledCount * 3]);

        int channel = report[1] >> 4;
        int command = report[1] & 0x0F;

        // requests are two bytes, everything else is an update
        if (report.Length == 2)
        {
            answers.Enqueue(command switch
            {
                0x0E => [0x00, .. _id],
                0x0F => [0x00, 3],
                0x01 => [0x00, (byte)channels.Length],
                0x0A => [0x00, (byte)channels[channel - 1].ledCount],
                0x0B => [0x00, (byte)channels[channel - 1].pin],
                _ => throw new InvalidOperationException($"Unknown request 0x{report[1]:X2}.")
            });
            return;
        }

        if ((command != 0x01) || (channel < 1) || (channel > _leds.Length)) return;

        byte[] leds = _leds[channel - 1];
        int offset = report[3] * PicoPiSDK.HID_OFFSET_MULTIPLIER;
        int length = Math.Min(PicoPiSDK.HID_OFFSET_MULTIPLIER, leds.Length - offset);
        if (length > 0)
            report.AsSpan(HID_HEADER_LENGTH, length).CopyTo(leds.AsSpan(offset));

        if (report[2] == 1)
            _shows.Add((channel, (byte[])leds.Clone()));
    }

    /// <summary>
    /// Plugs the Pico in again. It starts with black LEDs.
    /// </summary>
    public void Restart()
    {
        Read(() => _leds = []);
        IsPluggedIn = true;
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
