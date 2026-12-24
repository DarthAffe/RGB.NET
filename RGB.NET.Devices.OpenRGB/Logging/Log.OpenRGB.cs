using System;
using Microsoft.Extensions.Logging;
using RGB.NET.Core;

namespace RGB.NET.Devices.OpenRGB;

internal static partial class Log
{
    [LoggerMessage(EventId = 7000, Level = LogLevel.Information, Message = "Provider '{Provider}' connected to the OpenRGB server '{Server}' at {Host}:{Port} with protocol version {ProtocolVersion}.")]
    public static partial void ServerConnected(this ILogger logger, string provider, string server, string host, int port, uint protocolVersion);

    [LoggerMessage(EventId = 7001, Level = LogLevel.Warning, Message = "Provider '{Provider}' failed to read the controller {Index} of the OpenRGB server '{Server}'. It is skipped until it is read successfully.")]
    public static partial void ControllerReadFailed(this ILogger logger, Exception exception, string provider, string server, int index);

    [LoggerMessage(EventId = 7002, Level = LogLevel.Warning, Message = "Provider '{Provider}' failed to update the indices of its controllers after the device list of the server changed.")]
    public static partial void ControllerRefreshFailed(this ILogger logger, Exception exception, string provider);

    [LoggerMessage(EventId = 7003, Level = LogLevel.Warning, Message = "Provider '{Provider}' failed to connect to the OpenRGB server '{Server}'.")]
    public static partial void ServerConnectFailed(this ILogger logger, Exception exception, string provider, string server);

    [LoggerMessage(EventId = 7004, Level = LogLevel.Warning, Message = "Provider '{Provider}' lost the connection to the OpenRGB server '{Server}'.")]
    public static partial void ServerLost(this ILogger logger, Exception? exception, string provider, string server);

    [LoggerMessage(EventId = 7005, Level = LogLevel.Debug, Message = "Provider '{Provider}' connects to the OpenRGB server '{Server}' again in {Delay}.")]
    public static partial void ServerRetryScheduled(this ILogger logger, string provider, string server, TimeSpan delay);

    [LoggerMessage(EventId = 7006, Level = LogLevel.Debug, Message = "Provider '{Provider}' failed to connect to the OpenRGB server '{Server}' again.")]
    public static partial void ServerRetryFailed(this ILogger logger, Exception exception, string provider, string server);

    [LoggerMessage(EventId = 7007, Level = LogLevel.Warning, Message = "Device '{Device}' has more LEDs than there are LED ids, {Count} of them are left out.")]
    public static partial void LedsSkipped(this ILogger logger, DeviceId device, int count);

    [LoggerMessage(EventId = 7008, Level = LogLevel.Debug, Message = "The device list of the OpenRGB server '{Server}' changed while provider '{Provider}' read it. It is read again.")]
    public static partial void DeviceListChangedWhileRead(this ILogger logger, string provider, string server);

    [LoggerMessage(EventId = 7009, Level = LogLevel.Warning, Message = "The OpenRGB server '{Server}' did not send a controller requested by provider '{Provider}'. The device list is read again.")]
    public static partial void ControllerNotAnswered(this ILogger logger, Exception exception, string provider, string server);

    [LoggerMessage(EventId = 7010, Level = LogLevel.Warning, Message = "The controller {Index} of the OpenRGB server '{Server}' reported control characters to provider '{Provider}' (name: '{Name}', location: '{Location}', serial: '{Serial}'). They are left out of the id of its devices.")]
    public static partial void ControllerGarbled(this ILogger logger, string provider, string server, int index, string name, string location, string serial);
}
