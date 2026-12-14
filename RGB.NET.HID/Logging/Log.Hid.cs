using System;
using Microsoft.Extensions.Logging;
using RGB.NET.Core;

namespace RGB.NET.HID;

internal static partial class Log
{
    [LoggerMessage(EventId = 5000, Level = LogLevel.Warning, Message = "Failed to describe the HID-device '{Model}' at '{Path}'. It is skipped and tried again.")]
    public static partial void HidDeviceDescribeFailed(this ILogger logger, Exception exception, string model, string path);

    [LoggerMessage(EventId = 5001, Level = LogLevel.Information, Message = "The HID-device {VendorId:X4}:{ProductId:X4} '{ProductName}' is not defined. It was detected by its {DetectedBy} as {DeviceType} '{Model}'.")]
    public static partial void HidDeviceDetected(this ILogger logger, int vendorId, int productId, string? productName, HidDetectionModes detectedBy, RGBDeviceType deviceType, string model);

    [LoggerMessage(EventId = 5002, Level = LogLevel.Information, Message = "The HID-device {VendorId:X4}:{ProductId:X4} '{ProductName}' is neither defined nor detected. It is skipped.")]
    public static partial void HidDeviceNotDetected(this ILogger logger, int vendorId, int productId, string? productName);

    [LoggerMessage(EventId = 5003, Level = LogLevel.Warning, Message = "Failed to read the LampArray of the HID-device {VendorId:X4}:{ProductId:X4} at '{Path}'.")]
    public static partial void HidLampArrayReadFailed(this ILogger logger, Exception exception, int vendorId, int productId, string path);

    [LoggerMessage(EventId = 5004, Level = LogLevel.Warning, Message = "Failed to detect the HID-device {VendorId:X4}:{ProductId:X4}. It is skipped and tried again.")]
    public static partial void HidDeviceDetectFailed(this ILogger logger, Exception exception, int vendorId, int productId);

    [LoggerMessage(EventId = 5005, Level = LogLevel.Information, Message = "The HID-device {VendorId:X4}:{ProductId:X4} '{ProductName}' is not defined. It is skipped.")]
    public static partial void HidDeviceUndefined(this ILogger logger, int vendorId, int productId, string? productName);
}
