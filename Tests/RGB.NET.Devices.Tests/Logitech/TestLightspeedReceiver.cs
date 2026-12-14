using System.Collections.Generic;
using RGB.NET.Devices.Logitech;

namespace RGB.NET.Devices.Tests.Logitech;

/// <summary>
/// The HID++ interface of a Lightspeed receiver, answering the register requests with the wireless devices connected to it.
/// </summary>
internal sealed class TestLightspeedReceiver(int productId, params int[] wirelessProductIds)
    : ScriptedHidDevice(LogitechDeviceDefinitions.VENDOR_ID, productId, $@"\\?\hid#vid_046d&pid_{productId:x4}&mi_02#receiver", 7, DESCRIPTOR)
{
    #region Constants

    private const byte SHORT_MESSAGE = 0x10;
    private const byte RECEIVER_INDEX = 0xFF;

    // A vendor collection with the usage 1, like the one taking the short messages
    private static readonly byte[] DESCRIPTOR =
    [
        0x06, 0x00, 0xFF,       // Usage Page (Vendor 0xFF00)
        0x09, 0x01,             // Usage (1)
        0xA1, 0x01,             // Collection (Application)
        0x85, SHORT_MESSAGE,    //   Report ID
        0x75, 0x08,             //   Report Size (8)
        0x95, 0x06,             //   Report Count (6)
        0x15, 0x00,             //   Logical Minimum (0)
        0x26, 0xFF, 0x00,       //   Logical Maximum (255)
        0x09, 0x01,             //   Usage (1)
        0x81, 0x00,             //   Input
        0x09, 0x01,             //   Usage (1)
        0x91, 0x00,             //   Output
        0xC0                    // End Collection
    ];

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets or sets the product ids of the connected wireless devices.
    /// </summary>
    public int[] WirelessProductIds
    {
        get => Read(() => field);
        set => Read(() => field = value);
    } = wirelessProductIds;

    #endregion

    #region Methods

    protected override void Receive(byte[] report, Queue<byte[]> answers)
    {
        if ((report.Length < 7) || (report[0] != SHORT_MESSAGE) || (report[1] != RECEIVER_INDEX)) return;

        byte subId = report[2];
        byte register = report[3];
        switch (subId, register)
        {
            // The wireless notifications are on
            case (0x81, 0x00):
                answers.Enqueue([SHORT_MESSAGE, RECEIVER_INDEX, 0x81, 0x00, 0x00, 0x01, 0x00]);
                break;

            case (0x81, 0x02):
                answers.Enqueue([SHORT_MESSAGE, RECEIVER_INDEX, 0x81, 0x02, 0x00, (byte)WirelessProductIds.Length, 0x00]);
                break;

            // Every device is reported as if it was just connected, then the request is answered
            case (0x80, 0x02):
                for (int i = 0; i < WirelessProductIds.Length; i++)
                    answers.Enqueue([SHORT_MESSAGE, (byte)(i + 1), 0x41, 0x04, 0x00, (byte)WirelessProductIds[i], (byte)(WirelessProductIds[i] >> 8)]);

                answers.Enqueue([SHORT_MESSAGE, RECEIVER_INDEX, 0x80, 0x02, 0x00, 0x00, 0x00]);
                break;
        }
    }

    #endregion
}
