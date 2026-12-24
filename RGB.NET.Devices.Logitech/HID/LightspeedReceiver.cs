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
    private const byte ERROR = 0x8F;
    private const byte DEVICE_CONNECTION = 0x41;
    private const byte NOTIFICATIONS_REGISTER = 0x00;
    private const byte CONNECTION_STATE_REGISTER = 0x02;

    private const int REPORT_BUFFER_LENGTH = 64;

    // Other reports read while waiting for an answer, before the receiver counts as not answering
    private const int MAX_OTHER_REPORTS = 32;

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
    /// <returns>The product ids.</returns>
    /// <exception cref="IOException">The receiver cannot be opened or did not answer.</exception>
    /// <exception cref="UnauthorizedAccessException">The receiver is used exclusively by another program.</exception>
    /// <exception cref="TimeoutException">The receiver did not answer in time.</exception>
    internal static List<int> GetWirelessProductIds(HidDevice device)
    {
        using (HidStream stream = device.Open())
        {
            stream.ReadTimeout = TIMEOUT;
            stream.WriteTimeout = TIMEOUT;

            for (int tries = 1; ; tries++)
            {
                try
                {
                    return ReadWirelessProductIds(stream);
                }
                // G HUB and LGS talk to the receiver as well and can take the answers, so it is asked again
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

        // The receiver only reports its devices with wireless notifications on
        Request(stream, report, GET_REGISTER, NOTIFICATIONS_REGISTER);
        if ((report[5] & 0x01) == 0)
            Request(stream, report, SET_REGISTER, NOTIFICATIONS_REGISTER, data1: 0x01);

        Request(stream, report, GET_REGISTER, CONNECTION_STATE_REGISTER);
        int deviceCount = report[5];
        if (deviceCount == 0) return [];

        // The receiver reports every connected device as if it was just connected, the answer to the request can come before or between them
        Write(stream, SET_REGISTER, CONNECTION_STATE_REGISTER, data0: 0x02);

        bool answered = false;
        HashSet<byte> deviceIndices = [];
        List<int> productIds = [];
        for (int otherReports = 0; !answered || (productIds.Count < deviceCount);)
        {
            Read(stream, report);
            if (IsAnswer(report, SET_REGISTER, CONNECTION_STATE_REGISTER))
                answered = true;
            else if ((report[0] == SHORT_MESSAGE) && (report[1] != RECEIVER_INDEX) && (report[2] == DEVICE_CONNECTION))
            {
                if (deviceIndices.Add(report[1]))
                    productIds.Add((report[6] << 8) | report[5]);
            }
            else if (++otherReports > MAX_OTHER_REPORTS)
                throw new IOException("The receiver did not report its devices.");
        }

        return productIds;
    }

    // Devices and other programs send reports as well, so everything but the answer is skipped
    private static void Request(Stream stream, byte[] report, byte subId, byte register, byte data0 = 0, byte data1 = 0)
    {
        Write(stream, subId, register, data0, data1);

        for (int otherReports = 0; ; otherReports++)
        {
            if (otherReports > MAX_OTHER_REPORTS) throw new IOException("The receiver did not answer.");

            Read(stream, report);
            if (IsAnswer(report, subId, register)) return;
        }
    }

    /// <exception cref="IOException">The receiver rejected the request.</exception>
    private static bool IsAnswer(byte[] report, byte subId, byte register)
    {
        if ((report[0] != SHORT_MESSAGE) || (report[1] != RECEIVER_INDEX)) return false;
        if ((report[2] == ERROR) && (report[3] == subId) && (report[4] == register))
            throw new IOException($"The receiver rejected the request 0x{subId:X2} for the register 0x{register:X2} (error 0x{report[5]:X2}).");

        return (report[2] == subId) && (report[3] == register);
    }

    private static void Write(Stream stream, byte subId, byte register, byte data0 = 0, byte data1 = 0)
        => stream.Write([SHORT_MESSAGE, RECEIVER_INDEX, subId, register, data0, data1, 0x00]);

    private static void Read(Stream stream, byte[] report)
    {
        if (stream.Read(report, 0, report.Length) < SHORT_MESSAGE_LENGTH)
            throw new IOException("The receiver sent a report that is too short.");
    }

    #endregion
}
