using Microsoft.Extensions.Logging;

namespace RGB.NET.Devices.PlayStation;

internal static partial class Log
{
    [LoggerMessage(EventId = 16001, Level = LogLevel.Debug, Message = "Provider '{Provider}' failed to open a synchronous handle for the controller at '{DevicePath}' (ErrorCode: {ErrorCode}). The reports are written through HidSharp.")]
    public static partial void SynchronousHandleUnavailable(this ILogger logger, string provider, string devicePath, int errorCode);
}
