using System;
using Microsoft.Extensions.Logging;
using RGB.NET.Core;

namespace RGB.NET.Devices.DynamicLighting;

internal static partial class Log
{
    [LoggerMessage(EventId = 14000, Level = LogLevel.Information, Message = "Provider '{Provider}' connected to the Dynamic Lighting proxy {ProxyVersion} on the pipe '{PipeName}'.")]
    public static partial void ProxyConnected(this ILogger logger, string provider, string proxyVersion, string pipeName);

    [LoggerMessage(EventId = 14001, Level = LogLevel.Warning, Message = "Provider '{Provider}' skips the device '{DeviceName}' of the Dynamic Lighting proxy, it has no lamps or no id.")]
    public static partial void DeviceSkipped(this ILogger logger, string provider, string deviceName);

    [LoggerMessage(EventId = 14002, Level = LogLevel.Information, Message = "Provider '{Provider}' leaves the device '{DeviceName}' to '{Owner}', who claimed it in the Dynamic Lighting proxy. It is loaded once it is free.")]
    public static partial void DeviceClaimedElsewhere(this ILogger logger, string provider, string deviceName, string owner);

    [LoggerMessage(EventId = 14003, Level = LogLevel.Warning, Message = "Provider '{Provider}' failed to claim the device '{Device}' again after the control was resumed. It is connected again once the proxy offers it.")]
    public static partial void DeviceNotReclaimed(this ILogger logger, Exception exception, string provider, DeviceId device);

    [LoggerMessage(EventId = 14004, Level = LogLevel.Information, Message = "The device '{Device}' of provider '{Provider}' is shown: {IsShown}.")]
    public static partial void DeviceShownChanged(this ILogger logger, DeviceId device, string provider, bool isShown);

    [LoggerMessage(EventId = 14005, Level = LogLevel.Warning, Message = "The device '{Device}' of provider '{Provider}' is not shown for {Seconds} s. Choose the Dynamic Lighting proxy under Settings > Personalization > Dynamic Lighting > Background light control and check that the device is switched on there. An app in the foreground with Dynamic Lighting support takes the device as well.")]
    public static partial void DeviceNotShown(this ILogger logger, DeviceId device, string provider, double seconds);

    [LoggerMessage(EventId = 14006, Level = LogLevel.Warning, Message = "The Dynamic Lighting proxy rejected the colors of provider '{Provider}' for its device {Handle}: {Message} (ErrorCode: {Code})")]
    public static partial void ColorsRejected(this ILogger logger, string provider, int handle, string code, string message);

    [LoggerMessage(EventId = 14007, Level = LogLevel.Debug, Message = "Provider '{Provider}' failed to claim the device {Handle}, the Dynamic Lighting proxy removed it already.")]
    public static partial void DeviceGoneBeforeClaim(this ILogger logger, string provider, int handle);

    [LoggerMessage(EventId = 14008, Level = LogLevel.Warning, Message = "Provider '{Provider}' failed to claim the device '{Device}'. It is connected again once the proxy offers it.")]
    public static partial void DeviceNotClaimed(this ILogger logger, Exception exception, string provider, DeviceId device);
}
