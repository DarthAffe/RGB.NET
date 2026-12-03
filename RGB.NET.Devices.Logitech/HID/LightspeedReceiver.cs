using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HidSharp;
using HidSharp.Reports;

namespace RGB.NET.Devices.Logitech.HID;

/// <summary>
/// Asks Lightspeed receivers for the wireless devices connected to them, through HID++ 1.0 register requests.
/// </summary>
internal static class LightspeedReceiver
{
    #region Constants

    private const int TIMEOUT = 300;
    private const int MAX_TRIES = 5;

    private const byte SHORT_MESSAGE = 0x10;
    private const int SHORT_MESSAGE_LENGTH = 7;
    private const byte RECEIVER_INDEX = 0xFF;
    private const byte SET_REGISTER = 0x80;
    private const byte GET_REGISTER = 0x81;
    private const byte NOTIFICATIONS_REGISTER = 0x00;
    private const byte CONNECTION_STATE_REGISTER = 0x02;

    // a read returns one report, the buffer fits the long ones as well
    private const int REPORT_BUFFER_LENGTH = 64;

    #endregion

    #region Methods

    /// <summary>
    /// Checks whether the specified HID-interface of a receiver is the one taking the short HID++ messages.
    /// </summary>
    /// <param name="device">The HID-interface to check.</param>
    /// <returns><c>true</c> if the receiver is asked through this interface; otherwise, <c>false</c>.</returns>
    internal static bool IsControlInterface(HidDevice device)
    {
        if (!device.DevicePath.Contains("mi_02", StringComparison.OrdinalIgnoreCase)) return false;

        try
        {
            DeviceItem? item = device.GetReportDescriptor().DeviceItems.FirstOrDefault();
            return (item != null) && item.Usages.GetAllValues().Any(usage => (usage & 0xFFFF) == 1);
        }
        // Windows rebuilds the descriptor from the parsed data, which fails for some interfaces
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// Gets the product ids of the wireless devices connected to the receiver.
    /// </summary>
    /// <param name="device">The control interface of the receiver.</param>
    /// <returns>The product ids, empty if the interface can't be opened.</returns>
    /// <exception cref="IOException">The receiver didn't answer.</exception>
    /// <exception cref="TimeoutException">The receiver didn't answer in time.</exception>
    internal static List<int> GetWirelessProductIds(HidDevice device)
    {
        if (!device.TryOpen(out HidStream stream)) return [];

        using (stream)
        {
            stream.ReadTimeout = TIMEOUT;
            stream.WriteTimeout = TIMEOUT;

            for (int tries = 1; ; tries++)
            {
                try
                {
                    return ReadWirelessProductIds(stream);
                }
                // G HUB and LGS talk to the receiver as well and can take the answers, so it's asked again
                catch (Exception ex) when ((ex is IOException or TimeoutException) && (tries < MAX_TRIES)) { }
            }
        }
    }

    /// <summary>
    /// Reads the product ids of the wireless devices connected to the receiver.
    /// </summary>
    /// <param name="stream">The opened control interface of the receiver.</param>
    /// <returns>The product ids.</returns>
    internal static List<int> ReadWirelessProductIds(Stream stream)
    {
        byte[] report = new byte[REPORT_BUFFER_LENGTH];

        // the receiver only reports its devices with wireless notifications on
        Request(stream, report, GET_REGISTER, NOTIFICATIONS_REGISTER);
        if ((report[5] & 0x01) == 0)
            Request(stream, report, SET_REGISTER, NOTIFICATIONS_REGISTER, data1: 0x01);

        Request(stream, report, GET_REGISTER, CONNECTION_STATE_REGISTER);
        int deviceCount = report[5];
        if (deviceCount == 0) return [];

        // the receiver reports every connected device as if it was just connected, and answers the request itself
        Write(stream, SET_REGISTER, CONNECTION_STATE_REGISTER, data0: 0x02);

        List<int> productIds = [];
        for (int i = 0; i <= deviceCount; i++)
        {
            Read(stream, report);
            if (report[1] != RECEIVER_INDEX)
                productIds.Add((report[6] << 8) | report[5]);
        }

        return productIds;
    }

    private static void Request(Stream stream, byte[] report, byte subId, byte register, byte data0 = 0, byte data1 = 0)
    {
        Write(stream, subId, register, data0, data1);
        Read(stream, report);
    }

    private static void Write(Stream stream, byte subId, byte register, byte data0 = 0, byte data1 = 0)
        => stream.Write([SHORT_MESSAGE, RECEIVER_INDEX, subId, register, data0, data1, 0x00]);

    private static void Read(Stream stream, byte[] report)
    {
        if (stream.Read(report, 0, report.Length) < SHORT_MESSAGE_LENGTH)
            throw new IOException("The receiver sent a report that's too short.");
    }

    #endregion
}
