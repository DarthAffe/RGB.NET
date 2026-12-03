using System;
using Microsoft.Extensions.Logging;

namespace RGB.NET.Devices.PicoPi;

internal static partial class Log
{
    [LoggerMessage(EventId = 13000, Level = LogLevel.Warning, Message = "Provider '{Provider}' found an outdated firmware speaking protocol v{ProtocolVersion} on the Pico at '{DevicePath}'. Flash firmware v2 from https://github.com/DarthAffe/RGB.NET-PicoPi/releases.")]
    public static partial void OutdatedFirmware(this ILogger logger, string provider, string devicePath, int protocolVersion);

    [LoggerMessage(EventId = 13001, Level = LogLevel.Information, Message = "Provider '{Provider}' failed to open the bulk-interface of the Pico '{BoardId}'. The colors are sent through HID.")]
    public static partial void BulkUnavailable(this ILogger logger, Exception exception, string provider, string boardId);
}
