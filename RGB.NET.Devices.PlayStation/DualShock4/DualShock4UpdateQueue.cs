using System;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.PlayStation;

/// <inheritdoc />
/// <summary>
/// Represents the update-queue writing the lightbar of a DualShock 4.
/// </summary>
/// <remarks>
/// The reports are the ones of the hid-playstation driver of Linux, see dualshock4_output_report_usb and dualshock4_output_report_bt.
/// Rumble and blinking stay off.
/// </remarks>
internal sealed class DualShock4UpdateQueue : PlayStationUpdateQueue
{
    #region Constants

    internal const int USB_REPORT_LENGTH = 32;
    internal const int BLUETOOTH_REPORT_LENGTH = 78;

    private const byte USB_REPORT_ID = 0x05;
    private const byte BLUETOOTH_REPORT_ID = 0x11;

    // HID and CRC32, the lower 6 bits are the poll interval
    private const byte BLUETOOTH_HW_CONTROL = 0x80 | 0x40;

    private const byte VALID_FLAG0_LED = 0x02;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="DualShock4UpdateQueue"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue.</param>
    /// <param name="connection">The connection to the controller. It is owned by the queue.</param>
    /// <param name="transport">The connection of the controller.</param>
    internal DualShock4UpdateQueue(DeviceUpdateLoop loop, PlayStationConnection connection, PlayStationTransport transport)
        : base(loop, connection, transport, transport == PlayStationTransport.Bluetooth ? BLUETOOTH_REPORT_LENGTH : USB_REPORT_LENGTH)
    { }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void BuildReport(Span<byte> report, ReadOnlySpan<int> keys, ReadOnlySpan<Color> colors, bool isFirst)
    {
        Color lightbar = default;
        for (int i = 0; i < keys.Length; i++)
            if (keys[i] == 0)
                lightbar = colors[i];

        BuildReport(report, Transport, lightbar);
    }

    /// <summary>
    /// Builds the report showing the specified lightbar color.
    /// </summary>
    /// <param name="report">The report to build, all zero and as long as the transport needs.</param>
    /// <param name="transport">The connection of the controller.</param>
    /// <param name="lightbar">The color of the lightbar.</param>
    internal static void BuildReport(Span<byte> report, PlayStationTransport transport, Color lightbar)
    {
        if (transport == PlayStationTransport.Bluetooth)
        {
            report[0] = BLUETOOTH_REPORT_ID;
            report[1] = BLUETOOTH_HW_CONTROL;
            BuildCommon(report[3..], lightbar);
            PlayStationCrc32.Seal(report);
        }
        else
        {
            report[0] = USB_REPORT_ID;
            BuildCommon(report[1..], lightbar);
        }
    }

    // valid_flag0, valid_flag1, reserved, motor_right, motor_left, lightbar_red, lightbar_green, lightbar_blue, blink_on, blink_off
    private static void BuildCommon(Span<byte> common, Color lightbar)
    {
        common[0] = VALID_FLAG0_LED;
        common[5] = lightbar.R8;
        common[6] = lightbar.G8;
        common[7] = lightbar.B8;
    }

    #endregion
}
