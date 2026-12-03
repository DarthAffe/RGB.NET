using Microsoft.Extensions.Logging;

namespace RGB.NET.Devices.Msi;

internal static partial class Log
{
    [LoggerMessage(EventId = 12000, Level = LogLevel.Warning, Message = "Provider '{Provider}' could not set the style '{Style}' of LED {Index} of '{DeviceType}' (MSI error code {ErrorCode}: {Description}). The LED might not show the colors.")]
    public static partial void LedStyleNotSet(this ILogger logger, string provider, string style, string deviceType, int index, int errorCode, string description);
}
