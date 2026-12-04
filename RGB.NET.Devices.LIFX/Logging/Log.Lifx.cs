using System;
using Microsoft.Extensions.Logging;

namespace RGB.NET.Devices.LIFX;

internal static partial class Log
{
    [LoggerMessage(EventId = 17000, Level = LogLevel.Information, Message = "Provider '{Provider}' cannot use the LIFX device at '{Address}'. It is checked again with every poll.")]
    public static partial void DeviceUnreachable(this ILogger logger, Exception exception, string provider, string address);

    [LoggerMessage(EventId = 17001, Level = LogLevel.Warning, Message = "Provider '{Provider}' found the LIFX device '{DeviceId}' at '{Address}' and '{OtherAddress}'. Only the first is used.")]
    public static partial void DuplicateDevice(this ILogger logger, string provider, string deviceId, string address, string otherAddress);

    [LoggerMessage(EventId = 17002, Level = LogLevel.Warning, Message = "Provider '{Provider}' drives only the first {MaxZones} of the {ZoneCount} zones of the LIFX device at '{Address}'.")]
    public static partial void TooManyZones(this ILogger logger, string provider, string address, int zoneCount, int maxZones);

    [LoggerMessage(EventId = 17003, Level = LogLevel.Information, Message = "Provider '{Provider}' failed to search for LIFX devices at '{Address}'. It searches again with every poll.")]
    public static partial void DiscoveryFailed(this ILogger logger, Exception exception, string provider, string address);
}
