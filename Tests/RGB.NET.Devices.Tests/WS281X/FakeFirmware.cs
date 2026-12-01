using System;
using System.Linq;

namespace RGB.NET.Devices.Tests.WS281X;

/// <summary>
/// The protocol core of the Arduino sketch from Tests/NativeFakes, with a board like the one of the sketch.
/// Every instance is a booted Arduino, it starts with all LEDs black.
/// </summary>
internal sealed unsafe class FakeFirmware : NativeFake
{
    #region Constants

    public const int FIRMWARE_VERSION = 0x0200;

    #endregion

    #region Properties & Fields

    private readonly delegate* unmanaged[Cdecl]<int, ushort*, byte*, ushort, nint> _create;
    private readonly delegate* unmanaged[Cdecl]<nint, void> _destroy;
    private readonly delegate* unmanaged[Cdecl]<nint, byte*, int, void> _feed;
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
        _create = (delegate* unmanaged[Cdecl]<int, ushort*, byte*, ushort, nint>)GetExport("Fake_Create");
        _destroy = (delegate* unmanaged[Cdecl]<nint, void>)GetExport("Fake_Destroy");
        _feed = (delegate* unmanaged[Cdecl]<nint, byte*, int, void>)GetExport("Fake_Feed");
        _read = (delegate* unmanaged[Cdecl]<nint, byte*, int, int>)GetExport("Fake_Read");
        _getShowCount = (delegate* unmanaged[Cdecl]<nint, int>)GetExport("Fake_GetShowCount");
        _getShow = (delegate* unmanaged[Cdecl]<nint, int, byte*, int, int>)GetExport("Fake_GetShow");
    }

    #endregion

    #region Methods

    /// <summary>
    /// Boots the firmware with the specified channels, the one running before is gone.
    /// </summary>
    public void Boot(int[] ledCounts, int[] pins)
    {
        Reset();

        ushort[] counts = Array.ConvertAll(ledCounts, x => (ushort)x);
        byte[] pinBytes = Array.ConvertAll(pins, x => (byte)x);
        fixed (ushort* countsPointer = counts)
        fixed (byte* pinsPointer = pinBytes)
            _firmware = _create(counts.Length, countsPointer, pinsPointer, FIRMWARE_VERSION);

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
