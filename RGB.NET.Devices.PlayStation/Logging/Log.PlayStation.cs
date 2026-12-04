using Microsoft.Extensions.Logging;

namespace RGB.NET.Devices.PlayStation;

internal static partial class Log
{
    [LoggerMessage(EventId = 16000, Level = LogLevel.Warning, Message = "Provider '{Provider}' failed to open the {Model} at '{DevicePath}'. Another application might use it exclusively, like DS4Windows or reWASD in exclusive mode.")]
    public static partial void ControllerUnavailable(this ILogger logger, string provider, string model, string devicePath);

    [LoggerMessage(EventId = 16001, Level = LogLevel.Debug, Message = "Provider '{Provider}' failed to open a synchronous handle for the controller at '{DevicePath}' (ErrorCode: {ErrorCode}). The reports are written through HidSharp.")]
    public static partial void SynchronousHandleUnavailable(this ILogger logger, string provider, string devicePath, int errorCode);
}
