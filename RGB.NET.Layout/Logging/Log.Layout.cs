using Microsoft.Extensions.Logging;

namespace RGB.NET.Layout;

internal static partial class Log
{
    [LoggerMessage(EventId = 4000, Level = LogLevel.Warning, Message = "The layout '{Path}' could not be loaded: {Error}")]
    public static partial void LayoutLoadFailed(this ILogger logger, string path, LayoutError error);
}
