using System;
using System.Collections.Generic;
using System.Linq;
using RGB.NET.Devices.PicoPi;

namespace RGB.NET.Devices.Tests.PicoPi;

/// <summary>
/// A Pico running firmware v2, its firmware is the protocol core of the Pico. It answers on its HID-interface and records the colors it shows.
/// It restarts with all LEDs black when it is plugged in again.
/// </summary>
internal sealed class TestPico : ScriptedHidDevice, IDisposable
{
    #region Constants

    private const int REPORT_LENGTH = 65;
    private const int MAX_LEDS = 2048;

    #endregion

    #region Properties & Fields

    private readonly FakeFirmware _firmware = new();
    private readonly byte[] _id;
    private (int ledCount, int pin)[] _channels;
    private (int ledCount, int pin)[] _bootedChannels;
    private int _seenShows;

    /// <summary>
    /// Gets or sets the LED count and pin of every channel, as configured on the Pico. It is used when the Pico restarts.
    /// </summary>
    public (int ledCount, int pin)[] Channels
    {
        get => Read(() => _channels);
        set => Read(() => _channels = value);
    }

    private bool _breaksNextSet;
    /// <summary>
    /// Gets or sets a value indicating whether a color of the next SET arrives broken, so its CRC does not fit.
    /// </summary>
    public bool BreaksNextSet
    {
        get => Read(() => _breaksNextSet);
        set => Read(() => _breaksNextSet = value);
    }

    private readonly List<byte[][]> _shows = [];
    /// <summary>
    /// Gets the colors of all channels every time they were shown.
    /// </summary>
    public byte[][][] Shows => Read(() => _shows.ToArray());

    #endregion

    #region Constructors

    public TestPico(string path, byte[] id, params (int ledCount, int pin)[] channels)
        : base(PicoPiDeviceDefinitions.VENDOR_ID, PicoPiDeviceDefinitions.HID_BULK_CONTROLLER_PID, path, REPORT_LENGTH)
    {
        this._id = id;
        this._channels = channels;

        Boot();
    }

    #endregion

    #region Methods

    private void Boot()
    {
        _bootedChannels = _channels;
        _firmware.Boot([.. _bootedChannels.Select(x => x.ledCount)], [.. _bootedChannels.Select(x => x.pin)], _bootedChannels.Select(x => x.ledCount).Append(MAX_LEDS).Max(), _id);
        _seenShows = 0;
    }

    protected override void Receive(byte[] report, Queue<byte[]> answers)
    {
        // Without the report id
        byte[] data = report[1..];

        // The host starts every frame in a new report: count, SYNC, length, type, channel, offset, count, colors
        if (_breaksNextSet && (data.Length > 10) && (data[0] > 10) && (data[1] == 0xA5) && (data[4] == 0x02))
        {
            _breaksNextSet = false;
            data[10] ^= 0xFF;
        }

        _firmware.FeedReport(data);

        int showCount = _firmware.ShowCount;
        for (; _seenShows < showCount; _seenShows++)
        {
            byte[] colors = _firmware.GetShow(_seenShows);

            byte[][] channels = new byte[_bootedChannels.Length][];
            int offset = 0;
            for (int i = 0; i < channels.Length; i++)
            {
                channels[i] = colors[offset..(offset + (_bootedChannels[i].ledCount * 3))];
                offset += _bootedChannels[i].ledCount * 3;
            }

            _shows.Add(channels);
        }

        // Like the firmware, one report per answer
        byte[] written = _firmware.TakeAnswers();
        for (int position = 0; position < written.Length;)
        {
            int length = 4 + (written[position + 1] | (written[position + 2] << 8)) + 1;

            byte[] answer = new byte[REPORT_LENGTH];
            answer[1] = (byte)length;
            written.AsSpan(position, length).CopyTo(answer.AsSpan(2));
            answers.Enqueue(answer);

            position += length;
        }
    }

    /// <summary>
    /// Plugs the Pico in again. It restarts with the configured channels and black LEDs.
    /// </summary>
    public void Restart()
    {
        Read(() =>
        {
            Boot();
            return true;
        });
        IsPluggedIn = true;
    }

    public void Dispose() => _firmware.Dispose();

    #endregion
}

/// <summary>
/// A Pico running firmware v1. It answers the version command, the first byte of a report, with its version 1.
/// </summary>
internal sealed class TestV1Pico(string path) : ScriptedHidDevice(PicoPiDeviceDefinitions.VENDOR_ID, PicoPiDeviceDefinitions.HID_BULK_CONTROLLER_PID, path, REPORT_LENGTH)
{
    #region Constants

    private const int REPORT_LENGTH = 65;
    private const byte VERSION_COMMAND = 0x0F;

    #endregion

    #region Methods

    protected override void Receive(byte[] report, Queue<byte[]> answers)
    {
        if (report[1] != VERSION_COMMAND) return;

        byte[] answer = new byte[REPORT_LENGTH];
        answer[1] = 1;
        answers.Enqueue(answer);
    }

    #endregion
}
