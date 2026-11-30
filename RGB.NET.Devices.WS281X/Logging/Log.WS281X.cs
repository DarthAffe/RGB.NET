using System;
using Microsoft.Extensions.Logging;

namespace RGB.NET.Devices.WS281X;

internal static partial class Log
{
    [LoggerMessage(EventId = 9000, Level = LogLevel.Information, Message = "Provider '{Provider}' can't use the WS281X controller at '{Address}'. It's checked again with every poll.")]
    public static partial void ControllerUnreachable(this ILogger logger, Exception exception, string provider, string address);

    [LoggerMessage(EventId = 9001, Level = LogLevel.Warning, Message = "Provider '{Provider}' lost the connection to the WS281X controller at '{Address}'. It's connected again with the next poll.")]
    public static partial void ConnectionLost(this ILogger logger, Exception exception, string provider, string address);
}
