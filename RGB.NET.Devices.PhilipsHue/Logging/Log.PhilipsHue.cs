using System;
using Microsoft.Extensions.Logging;

namespace RGB.NET.Devices.PhilipsHue;

internal static partial class Log
{
    [LoggerMessage(EventId = 20000, Level = LogLevel.Information, Message = "Provider '{Provider}' cannot use the Philips Hue bridge at '{Address}'. It is checked again with every poll.")]
    public static partial void BridgeUnreachable(this ILogger logger, Exception exception, string provider, string address);

    [LoggerMessage(EventId = 20001, Level = LogLevel.Warning, Message = "Provider '{Provider}' found the Philips Hue bridge '{BridgeId}' at '{Address}' and '{OtherAddress}'. A bridge streams to one entertainment configuration at a time, only the first is used.")]
    public static partial void DuplicateBridge(this ILogger logger, string provider, string bridgeId, string address, string otherAddress);

    [LoggerMessage(EventId = 20002, Level = LogLevel.Warning, Message = "Provider '{Provider}' cannot start streaming to the Philips Hue bridge at '{Address}'. It is tried again with every poll.")]
    public static partial void StreamingFailed(this ILogger logger, Exception exception, string provider, string address);

    [LoggerMessage(EventId = 20003, Level = LogLevel.Information, Message = "Provider '{Provider}' waits until no other application streams to the entertainment configuration of the Philips Hue bridge at '{Address}'. It is checked again with every poll.")]
    public static partial void StreamedByOtherApplication(this ILogger logger, string provider, string address);

    [LoggerMessage(EventId = 20004, Level = LogLevel.Information, Message = "Provider '{Provider}' lost the stream to the Philips Hue bridge at '{Address}'. It is started again.")]
    public static partial void StreamLost(this ILogger logger, Exception? exception, string provider, string address);

    [LoggerMessage(EventId = 20005, Level = LogLevel.Warning, Message = "Provider '{Provider}' cannot stop streaming to the Philips Hue bridge at '{Address}'. The bridge ends it a few seconds after the last colors.")]
    public static partial void StopFailed(this ILogger logger, Exception exception, string provider, string address);

    [LoggerMessage(EventId = 20006, Level = LogLevel.Warning, Message = "Provider '{Provider}' streams to the entertainment configuration '{Configuration}' of the Philips Hue bridge at '{Address}', the first by name of {Configurations}. Set the one to stream to in the definition.")]
    public static partial void ConfigurationChosen(this ILogger logger, string provider, string address, string configuration, string configurations);
}
