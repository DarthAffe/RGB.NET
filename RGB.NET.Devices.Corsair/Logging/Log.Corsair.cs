using System;
using Microsoft.Extensions.Logging;

namespace RGB.NET.Devices.Corsair;

internal static partial class Log
{
    [LoggerMessage(EventId = 6000, Level = LogLevel.Warning, Message = "Provider '{Provider}' failed to subscribe to the device events of iCUE (ErrorCode: {Error}). New and removed devices are only found by polling.")]
    public static partial void DeviceEventsUnavailable(this ILogger logger, string provider, CorsairError error);

    [LoggerMessage(EventId = 6001, Level = LogLevel.Warning, Message = "Provider '{Provider}' failed to read the iCUE device '{Model}' ({SdkDeviceId}). It is skipped until it is read successfully.")]
    public static partial void DeviceReadFailed(this ILogger logger, Exception exception, string provider, string model, string sdkDeviceId);
}
