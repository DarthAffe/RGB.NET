using System;
using Microsoft.Extensions.Logging;

namespace RGB.NET.Devices.DMX;

internal static partial class Log
{
    [LoggerMessage(EventId = 10000, Level = LogLevel.Information, Message = "Provider '{Provider}' failed to resolve the E1.31 receiver '{Hostname}'. It is checked again with every poll.")]
    public static partial void ReceiverUnresolved(this ILogger logger, Exception exception, string provider, string hostname);
}
