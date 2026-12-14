using System;
using Microsoft.Extensions.Logging;

namespace RGB.NET.Devices.DDP;

internal static partial class Log
{
    [LoggerMessage(EventId = 19000, Level = LogLevel.Information, Message = "Provider '{Provider}' failed to resolve the DDP receiver '{Hostname}'. It is checked again with every poll.")]
    public static partial void ReceiverUnresolved(this ILogger logger, Exception exception, string provider, string hostname);
}
