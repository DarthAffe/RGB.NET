using System;
using Microsoft.Extensions.Logging;

namespace RGB.NET.Devices.Nanoleaf;

internal static partial class Log
{
    [LoggerMessage(EventId = 18000, Level = LogLevel.Information, Message = "Provider '{Provider}' cannot use the Nanoleaf device at '{Address}'. It is checked again with every poll.")]
    public static partial void DeviceUnreachable(this ILogger logger, Exception exception, string provider, string address);

    [LoggerMessage(EventId = 18001, Level = LogLevel.Warning, Message = "Provider '{Provider}' found the Nanoleaf device '{DeviceId}' at '{Address}' and '{OtherAddress}'. Only the first is used.")]
    public static partial void DuplicateDevice(this ILogger logger, string provider, string deviceId, string address, string otherAddress);

    [LoggerMessage(EventId = 18002, Level = LogLevel.Warning, Message = "Provider '{Provider}' drives only the first {MaxPanels} of the {PanelCount} panels of the Nanoleaf device at '{Address}'.")]
    public static partial void TooManyPanels(this ILogger logger, string provider, string address, int panelCount, int maxPanels);

    [LoggerMessage(EventId = 18003, Level = LogLevel.Warning, Message = "Provider '{Provider}' cannot start the external control of the Nanoleaf device at '{Address}'. It is tried again.")]
    public static partial void ExternalControlFailed(this ILogger logger, Exception exception, string provider, string address);

    [LoggerMessage(EventId = 18004, Level = LogLevel.Warning, Message = "Provider '{Provider}' cannot show the previous effect of the Nanoleaf device at '{Address}' again.")]
    public static partial void RestoreFailed(this ILogger logger, Exception exception, string provider, string address);

    [LoggerMessage(EventId = 18005, Level = LogLevel.Debug, Message = "Provider '{Provider}' starts the external control of the Nanoleaf device at '{Address}' again, another effect was picked.")]
    public static partial void ExternalControlTakenBack(this ILogger logger, string provider, string address);
}
