using Microsoft.Extensions.Logging;

namespace RGB.NET.Layout;

internal static partial class Log
{
    [LoggerMessage(EventId = 4000, Level = LogLevel.Warning, Message = "Failed to load the layout '{Path}': {Error}")]
    public static partial void LayoutLoadFailed(this ILogger logger, string path, LayoutError error);

    [LoggerMessage(EventId = 4001, Level = LogLevel.Information, Message = "The layout '{Path}' uses the deprecated XML format. It can be converted to JSON with 'rgbnet-layout convert'.")]
    public static partial void LegacyLayoutLoaded(this ILogger logger, string path);
}
