using System;
using Microsoft.Extensions.Logging;

namespace RGB.NET.HID;

internal static partial class Log
{
    [LoggerMessage(EventId = 5000, Level = LogLevel.Warning, Message = "Describing the HID-device '{Model}' at '{Path}' failed. It's skipped until the device list changes again.")]
    public static partial void HidDeviceDescribeFailed(this ILogger logger, Exception exception, string model, string path);
}
