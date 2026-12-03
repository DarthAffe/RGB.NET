using System;
using Microsoft.Extensions.Logging;
using RGB.NET.Core;

namespace RGB.NET.Hosting;

internal static partial class Log
{
    [LoggerMessage(EventId = 15000, Level = LogLevel.Information, Message = "Provider '{Provider}' was added in state {State} with {DeviceCount} devices.")]
    public static partial void ProviderAdded(this ILogger logger, string provider, ProviderState state, int deviceCount);

    [LoggerMessage(EventId = 15001, Level = LogLevel.Error, Message = "Provider '{Provider}' could not be stopped.")]
    public static partial void ProviderStopFailed(this ILogger logger, Exception exception, string provider);
}
