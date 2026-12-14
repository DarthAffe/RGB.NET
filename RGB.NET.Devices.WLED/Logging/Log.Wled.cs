using System;
using Microsoft.Extensions.Logging;

namespace RGB.NET.Devices.WLED;

internal static partial class Log
{
    [LoggerMessage(EventId = 8000, Level = LogLevel.Information, Message = "Provider '{Provider}' cannot use the WLED device at '{Address}'. It is checked again with every poll.")]
    public static partial void DeviceUnreachable(this ILogger logger, Exception exception, string provider, string address);

    [LoggerMessage(EventId = 8001, Level = LogLevel.Warning, Message = "Provider '{Provider}' found the WLED device '{DeviceId}' at '{Address}' and '{OtherAddress}'. Only the first is used.")]
    public static partial void DuplicateDevice(this ILogger logger, string provider, string deviceId, string address, string otherAddress);

    [LoggerMessage(EventId = 8002, Level = LogLevel.Warning, Message = "Provider '{Provider}' drives only the first {MaxLeds} of the {LedCount} LEDs of the WLED device at '{Address}'.")]
    public static partial void TooManyLeds(this ILogger logger, string provider, string address, int ledCount, int maxLeds);

    [LoggerMessage(EventId = 8003, Level = LogLevel.Warning, Message = "Provider '{Provider}' cannot drive the WLED device at '{Address}', its version '{Version}' does not receive DDP. Update it to WLED {DdpVersion} or newer.")]
    public static partial void DdpNotSupported(this ILogger logger, string provider, string address, string version, string ddpVersion);
}
