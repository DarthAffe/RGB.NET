using System;
using System.Linq;

namespace RGB.NET.Devices.Tests;

/// <summary>
/// The protocol core of the Arduino sketch and the Pico firmware from Tests/NativeFakes, with a board like theirs.
/// Every boot is a restarted board, it starts with all LEDs black.
/// </summary>
internal sealed unsafe class FakeFirmware : NativeFake
{
    #region Constants

    public const int FIRMWARE_VERSION = 0x0200;

    #endregion

    #region Properties & Fields

    private readonly delegate* unmanaged[Cdecl]<int, ushort*, byte*, ushort, ushort, byte*, int, nint> _create;
    private readonly delegate* unmanaged[Cdecl]<nint, void> _destroy;
    private readonly delegate* unmanaged[Cdecl]<nint, byte*, int, void> _feed;
    private readonly delegate* unmanaged[Cdecl]<nint, byte*, int, void> _feedReport;
    private readonly delegate* unmanaged[Cdecl]<nint, byte*, int, int> _read;
    private readonly delegate* unmanaged[Cdecl]<nint, int> _getShowCount;
    private readonly delegate* unmanaged[Cdecl]<nint, int, byte*, int, int> _getShow;

    private nint _firmware;
    private int _totalLeds;

    #endregion

    #region Constructors

    public FakeFirmware()
        : base("rgbnet_firmware")
    {
        _create = (delegate* unmanaged[Cdecl]<int, ushort*, byte*, ushort, ushort, byte*, int, nint>)GetExport("Fake_Create");
        _destroy = (delegate* unmanaged[Cdecl]<nint, void>)GetExport("Fake_Destroy");
        _feed = (delegate* unmanaged[Cdecl]<nint, byte*, int, void>)GetExport("Fake_Feed");
        _feedReport = (delegate* unmanaged[Cdecl]<nint, byte*, int, void>)GetExport("Fake_FeedReport");
        _read = (delegate* unmanaged[Cdecl]<nint, byte*, int, int>)GetExport("Fake_Read");
        _getShowCount = (delegate* unmanaged[Cdecl]<nint, int>)GetExport("Fake_GetShowCount");
        _getShow = (delegate* unmanaged[Cdecl]<nint, int, byte*, int, int>)GetExport("Fake_GetShow");
    }

    #endregion

    #region Methods

    /// <summary>
    /// Boots the firmware with the specified channels, the one running before is gone.
    /// </summary>
    /// <param name="ledCounts">The number of LEDs of every channel.</param>
    /// <param name="pins">The pin of every channel.</param>
    /// <param name="maxLeds">The highest number of LEDs per channel, 0 for the longest channel like the sketch.</param>
    /// <param name="id">The id of the board, empty if it has none like the sketch.</param>
    public void Boot(int[] ledCounts, int[] pins, int maxLeds = 0, byte[] id = null)
    {
        Reset();

        ushort[] counts = Array.ConvertAll(ledCounts, x => (ushort)x);
        byte[] pinBytes = Array.ConvertAll(pins, x => (byte)x);
        id ??= [];
        fixed (ushort* countsPointer = counts)
        fixed (byte* pinsPointer = pinBytes)
        fixed (byte* idPointer = id)
            _firmware = _create(counts.Length, countsPointer, pinsPointer, FIRMWARE_VERSION, (ushort)maxLeds, idPointer, id.Length);

        if (_firmware == 0) throw new InvalidOperationException("The firmware refused the board.");
        _totalLeds = ledCounts.Sum();
    }

    /// <summary>
    /// Feeds the specified received bytes to the firmware.
    /// </summary>
    public void Feed(ReadOnlySpan<byte> data)
    {
        fixed (byte* pointer = data)
            _feed(_firmware, pointer, data.Length);
    }

    /// <summary>
    /// Feeds the specified received HID report to the firmware, without its report id.
    /// </summary>
    public void FeedReport(ReadOnlySpan<byte> report)
    {
        fixed (byte* pointer = report)
            _feedReport(_firmware, pointer, report.Length);
    }

    /// <summary>
    /// Takes the answers the firmware wrote.
    /// </summary>
    public byte[] TakeAnswers()
    {
        byte[] buffer = new byte[4096];
        int count;
        fixed (byte* pointer = buffer)
            count = _read(_firmware, pointer, buffer.Length);

        return buffer[..count];
    }

    /// <summary>
    /// Gets the number of shows since the firmware booted.
    /// </summary>
    public int ShowCount => _getShowCount(_firmware);

    /// <summary>
    /// Gets the colors of all channels at the specified show, one after another.
    /// </summary>
    public byte[] GetShow(int show)
    {
        byte[] colors = new byte[Math.Max(_totalLeds * 3, 1)];
        fixed (byte* pointer = colors)
            _getShow(_firmware, show, pointer, colors.Length);

        return colors[..(_totalLeds * 3)];
    }

    protected override void Reset()
    {
        if (_firmware != 0)
        {
            _destroy(_firmware);
            _firmware = 0;
        }
    }

    #endregion
}
