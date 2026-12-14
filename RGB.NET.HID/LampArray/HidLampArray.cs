using System;
using System.Linq;
using HidSharp;
using HidSharp.Reports;

namespace RGB.NET.HID;

/// <summary>
/// Provides access to the HID LampArray (Windows Dynamic Lighting) a device describes itself with.
/// </summary>
public static class HidLampArray
{
    #region Constants

    private const uint USAGE_PAGE = 0x59;
    private const uint LAMP_ARRAY = (USAGE_PAGE << 16) | 0x01;
    private const uint LAMP_COUNT = (USAGE_PAGE << 16) | 0x03;
    private const uint BOUNDING_BOX_WIDTH = (USAGE_PAGE << 16) | 0x04;
    private const uint BOUNDING_BOX_HEIGHT = (USAGE_PAGE << 16) | 0x05;
    private const uint BOUNDING_BOX_DEPTH = (USAGE_PAGE << 16) | 0x06;
    private const uint LAMP_ARRAY_KIND = (USAGE_PAGE << 16) | 0x07;
    private const uint MIN_UPDATE_INTERVAL = (USAGE_PAGE << 16) | 0x08;

    #endregion

    #region Methods

    /// <summary>
    /// Checks whether the specified HID-interface describes a LampArray.
    /// </summary>
    /// <remarks>
    /// Only the report descriptor is read, the device is not opened.
    /// </remarks>
    /// <param name="device">The HID-interface to check.</param>
    /// <returns><c>true</c> if the interface has a LampArray with an attributes report; <c>false</c> if it has not or its report descriptor cannot be read.</returns>
    public static bool HasLampArray(HidDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);

        return TryGetDescriptor(device, out ReportDescriptor? descriptor) && (FindAttributesReport(descriptor) != null);
    }

    /// <summary>
    /// Reads the attributes of the LampArray of the specified HID-interface.
    /// </summary>
    /// <remarks>
    /// The interface is opened to read the feature report, nothing is written.
    /// </remarks>
    /// <param name="device">The HID-interface to read.</param>
    /// <returns>The attributes of the LampArray.</returns>
    /// <exception cref="NotSupportedException">The interface has no LampArray.</exception>
    /// <exception cref="System.IO.IOException">Reading the feature report failed.</exception>
    public static HidLampArrayAttributes ReadAttributes(HidDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);

        Report report = (TryGetDescriptor(device, out ReportDescriptor? descriptor) ? FindAttributesReport(descriptor) : null)
                     ?? throw new NotSupportedException($"The HID-device at '{device.DevicePath}' has no LampArray.");

        // Windows wants a buffer as long as the longest feature report, the parser only reads the attributes
        byte[] buffer = new byte[Math.Max(report.Length, device.GetMaxFeatureReportLength())];
        buffer[0] = report.ReportID;
        using (HidStream stream = device.Open())
            stream.GetFeature(buffer);

        return ParseAttributes(report, buffer);
    }

    private static bool TryGetDescriptor(HidDevice device, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ReportDescriptor? descriptor)
    {
        try
        {
            descriptor = device.GetReportDescriptor();
            return true;
        }
        // Windows rebuilds the descriptor from the parsed data, which fails for some interfaces, and broken descriptors do not parse
        catch (Exception)
        {
            descriptor = null;
            return false;
        }
    }

    /// <summary>
    /// Gets the feature report containing the lamp count inside a LampArray collection.
    /// </summary>
    /// <param name="descriptor">The report descriptor to search.</param>
    /// <returns>The attributes report, <c>null</c> if there is none.</returns>
    internal static Report? FindAttributesReport(ReportDescriptor descriptor)
        => descriptor.DeviceItems
                     .Where(item => item.Usages.GetAllValues().Contains(LAMP_ARRAY))
                     .SelectMany(item => item.Reports)
                     .FirstOrDefault(report => (report.ReportType == ReportType.Feature) && report.DataItems.Any(data => data.Usages.GetAllValues().Contains(LAMP_COUNT)));

    /// <summary>
    /// Parses the attributes from the data of the specified attributes report.
    /// </summary>
    /// <param name="report">The attributes report.</param>
    /// <param name="buffer">The data of the report, starting with the report id.</param>
    /// <returns>The attributes.</returns>
    internal static HidLampArrayAttributes ParseAttributes(Report report, byte[] buffer)
    {
        uint lampCount = 0, width = 0, height = 0, depth = 0, kind = 0, minUpdateInterval = 0;
        report.Read(buffer, 0, (data, bitOffset, dataItem, _) =>
        {
            for (int element = 0; element < dataItem.ElementCount; element++)
            {
                uint value = dataItem.ReadRaw(data, bitOffset, element);
                switch (dataItem.Usages.GetValuesFromIndex(element).FirstOrDefault())
                {
                    case LAMP_COUNT: lampCount = value; break;
                    case BOUNDING_BOX_WIDTH: width = value; break;
                    case BOUNDING_BOX_HEIGHT: height = value; break;
                    case BOUNDING_BOX_DEPTH: depth = value; break;
                    case LAMP_ARRAY_KIND: kind = value; break;
                    case MIN_UPDATE_INTERVAL: minUpdateInterval = value; break;
                }
            }
        });

        return new HidLampArrayAttributes((LampArrayKind)kind, ToInt(lampCount), ToInt(width), ToInt(height), ToInt(depth), TimeSpan.FromMicroseconds(minUpdateInterval));
    }

    private static int ToInt(uint value) => (int)Math.Min(value, int.MaxValue);

    #endregion
}
