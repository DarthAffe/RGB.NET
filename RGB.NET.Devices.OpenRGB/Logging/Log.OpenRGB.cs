using System;
using Microsoft.Extensions.Logging;

namespace RGB.NET.Devices.OpenRGB;

internal static partial class Log
{
    [LoggerMessage(EventId = 7000, Level = LogLevel.Information, Message = "Provider '{Provider}' connected to the OpenRGB server at {Host}:{Port} with protocol version {ProtocolVersion}.")]
    public static partial void ServerConnected(this ILogger logger, string provider, string host, int port, uint protocolVersion);

    [LoggerMessage(EventId = 7001, Level = LogLevel.Warning, Message = "Provider '{Provider}' could not read the OpenRGB controller {Index}. It is skipped until it is read successfully.")]
    public static partial void ControllerReadFailed(this ILogger logger, Exception exception, string provider, int index);

    [LoggerMessage(EventId = 7002, Level = LogLevel.Warning, Message = "Provider '{Provider}' could not update the indices of its controllers after the device list of the server changed.")]
    public static partial void ControllerRefreshFailed(this ILogger logger, Exception exception, string provider);
}
