using System;
using Microsoft.Extensions.Logging;
using RGB.NET.Core;

namespace RGB.NET.HID;

internal static partial class Log
{
    [LoggerMessage(EventId = 5000, Level = LogLevel.Warning, Message = "Describing the HID-device '{Model}' at '{Path}' failed. It is skipped until the device list changes again.")]
    public static partial void HidDeviceDescribeFailed(this ILogger logger, Exception exception, string model, string path);

    [LoggerMessage(EventId = 5001, Level = LogLevel.Information, Message = "The HID-device {VendorId:X4}:{ProductId:X4} '{ProductName}' is not defined. It was detected by its {DetectedBy} as {DeviceType} '{Model}'.")]
    public static partial void HidDeviceDetected(this ILogger logger, int vendorId, int productId, string? productName, HidDetectionModes detectedBy, RGBDeviceType deviceType, string model);

    [LoggerMessage(EventId = 5002, Level = LogLevel.Information, Message = "The HID-device {VendorId:X4}:{ProductId:X4} '{ProductName}' is not defined and could not be detected. It is skipped.")]
    public static partial void HidDeviceNotDetected(this ILogger logger, int vendorId, int productId, string? productName);

    [LoggerMessage(EventId = 5003, Level = LogLevel.Warning, Message = "Reading the LampArray of the HID-device {VendorId:X4}:{ProductId:X4} at '{Path}' failed.")]
    public static partial void HidLampArrayReadFailed(this ILogger logger, Exception exception, int vendorId, int productId, string path);

    [LoggerMessage(EventId = 5004, Level = LogLevel.Warning, Message = "Detecting the HID-device {VendorId:X4}:{ProductId:X4} failed. It is skipped until the device list changes again.")]
    public static partial void HidDeviceDetectFailed(this ILogger logger, Exception exception, int vendorId, int productId);
}
