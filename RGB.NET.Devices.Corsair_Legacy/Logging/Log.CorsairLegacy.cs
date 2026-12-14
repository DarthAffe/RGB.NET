using Microsoft.Extensions.Logging;

namespace RGB.NET.Devices.CorsairLegacy;

internal static partial class Log
{
    [LoggerMessage(EventId = 11000, Level = LogLevel.Warning, Message = "Provider '{Provider}' failed to set its layer priority in CUE (ErrorCode: {Error}). CUE might draw over it.")]
    public static partial void LayerPriorityNotSet(this ILogger logger, string provider, CorsairError error);
}
