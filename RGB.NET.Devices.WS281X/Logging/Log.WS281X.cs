using System;
using Microsoft.Extensions.Logging;

namespace RGB.NET.Devices.WS281X;

internal static partial class Log
{
    [LoggerMessage(EventId = 9000, Level = LogLevel.Information, Message = "Provider '{Provider}' cannot use the WS281X controller at '{Address}'. It is checked again when devices are plugged in or out, and every fallback poll interval.")]
    public static partial void ControllerUnreachable(this ILogger logger, Exception exception, string provider, string address);

    [LoggerMessage(EventId = 9001, Level = LogLevel.Warning, Message = "Provider '{Provider}' lost the connection to the WS281X controller at '{Address}'. It is connected again right away if it answers.")]
    public static partial void ConnectionLost(this ILogger logger, Exception exception, string provider, string address);

    [LoggerMessage(EventId = 9002, Level = LogLevel.Warning, Message = "Provider '{Provider}' found an outdated sketch speaking protocol v{ProtocolVersion} on the WS281X controller at '{Address}'. Flash the sketch that comes with this version of RGB.NET.")]
    public static partial void OutdatedFirmware(this ILogger logger, string provider, string address, int protocolVersion);

    [LoggerMessage(EventId = 9003, Level = LogLevel.Warning, Message = "Provider '{Provider}' drives only the first {MaxLeds} of the {LedCount} LEDs on channel {Channel} of the WS281X controller at '{Address}'.")]
    public static partial void TooManyLeds(this ILogger logger, string provider, string address, int channel, int ledCount, int maxLeds);
}
