using Microsoft.Extensions.Logging;

namespace RGB.NET.Devices.Razer;

internal static partial class Log
{
    [LoggerMessage(EventId = 21000, Level = LogLevel.Warning, Message = "Provider '{Provider}' ignored the unknown result {Result} of the Razer-SDK initialization. The x86-SDK is known to return those.")]
    public static partial void UnknownInitResultIgnored(this ILogger logger, string provider, int result);
}
