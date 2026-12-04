using System;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.PlayStation;

/// <inheritdoc />
/// <summary>
/// Represents the update-queue writing the lightbar and the player LEDs of a DualSense or DualSense Edge.
/// </summary>
/// <remarks>
/// The reports are the ones of the hid-playstation driver of Linux, see dualsense_output_report_common.
/// Rumble, audio and the mic-mute LED stay with the controller.
/// </remarks>
internal sealed class DualSenseUpdateQueue : PlayStationUpdateQueue
{
    #region Constants

    internal const int USB_REPORT_LENGTH = 63;
    internal const int BLUETOOTH_REPORT_LENGTH = 78;

    private const byte USB_REPORT_ID = 0x02;
    private const byte BLUETOOTH_REPORT_ID = 0x31;
    private const byte BLUETOOTH_TAG = 0x10;

    // The mic-mute LED (bit 0) is not set, the firmware keeps showing whether the button muted the microphone
    private const byte VALID_FLAG1_LIGHTBAR = 0x04;
    private const byte VALID_FLAG1_PLAYER_INDICATOR = 0x10;

    // Fades out the light the controller shows after it is connected, it covers the lightbar until then
    private const byte VALID_FLAG2_LIGHTBAR_SETUP = 0x02;
    private const byte LIGHTBAR_SETUP_LIGHT_OUT = 0x02;

    #endregion

    #region Properties & Fields

    private byte _sequence;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="DualSenseUpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue.</param>
    /// <param name="connection">The connection to the controller. It is owned by the queue.</param>
    /// <param name="transport">The connection of the controller.</param>
    internal DualSenseUpdateQueue(DeviceUpdateLoop loop, PlayStationConnection connection, PlayStationTransport transport)
        : base(loop, connection, transport, transport == PlayStationTransport.Bluetooth ? BLUETOOTH_REPORT_LENGTH : USB_REPORT_LENGTH)
    { }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void BuildReport(Span<byte> report, ReadOnlySpan<int> keys, ReadOnlySpan<Color> colors, bool isFirst)
    {
        Color lightbar = default;
        byte playerLeds = 0;
        for (int i = 0; i < keys.Length; i++)
        {
            if (keys[i] == 0)
                lightbar = colors[i];
            else if (IsOn(colors[i]))
                playerLeds |= (byte)(1 << (keys[i] - 1));
        }

        BuildReport(report, Transport, lightbar, playerLeds, isFirst, _sequence);
        _sequence = (byte)((_sequence + 1) & 0x0F);
    }

    /// <summary>
    /// Builds the report showing the specified colors.
    /// </summary>
    /// <param name="report">The report to build, all zero and as long as the transport needs.</param>
    /// <param name="transport">The connection of the controller.</param>
    /// <param name="lightbar">The color of the lightbar.</param>
    /// <param name="playerLeds">The player LEDs that are on, bit 0 is the left one.</param>
    /// <param name="setup">A value indicating whether the light of the connect is faded out, the first report after opening the controller does it.</param>
    /// <param name="sequence">The sequence number of the report from 0 to 15, only sent through bluetooth.</param>
    internal static void BuildReport(Span<byte> report, PlayStationTransport transport, Color lightbar, byte playerLeds, bool setup, byte sequence)
    {
        if (transport == PlayStationTransport.Bluetooth)
        {
            report[0] = BLUETOOTH_REPORT_ID;
            report[1] = (byte)(sequence << 4);
            report[2] = BLUETOOTH_TAG;
            BuildCommon(report[3..], lightbar, playerLeds, setup);
            PlayStationCrc32.Seal(report);
        }
        else
        {
            report[0] = USB_REPORT_ID;
            BuildCommon(report[1..], lightbar, playerLeds, setup);
        }
    }

    // valid_flag1 at 1, valid_flag2 at 38, lightbar_setup at 41, player_leds at 43, lightbar_red, lightbar_green and lightbar_blue at 44
    private static void BuildCommon(Span<byte> common, Color lightbar, byte playerLeds, bool setup)
    {
        common[1] = VALID_FLAG1_LIGHTBAR | VALID_FLAG1_PLAYER_INDICATOR;

        if (setup)
        {
            common[38] = VALID_FLAG2_LIGHTBAR_SETUP;
            common[41] = LIGHTBAR_SETUP_LIGHT_OUT;
        }

        common[43] = (byte)(playerLeds & 0x1F);
        common[44] = lightbar.R8;
        common[45] = lightbar.G8;
        common[46] = lightbar.B8;
    }

    private static bool IsOn(Color color) => (color.R8 | color.G8 | color.B8) != 0;

    #endregion
}
