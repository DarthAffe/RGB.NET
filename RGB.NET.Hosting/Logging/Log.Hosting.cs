using System;
using Microsoft.Extensions.Logging;
using RGB.NET.Core;

namespace RGB.NET.Hosting;

internal static partial class Log
{
    [LoggerMessage(EventId = 15000, Level = LogLevel.Information, Message = "Provider '{Provider}' was added in state {State} with {DeviceCount} devices.")]
    public static partial void ProviderAdded(this ILogger logger, string provider, ProviderState state, int deviceCount);

    [LoggerMessage(EventId = 15001, Level = LogLevel.Error, Message = "Failed to stop provider '{Provider}'.")]
    public static partial void ProviderStopFailed(this ILogger logger, Exception exception, string provider);

    [LoggerMessage(EventId = 15002, Level = LogLevel.Warning, Message = "Provider '{Provider}' is not ready ({State}): {Problem}")]
    public static partial void ProviderStartProblem(this ILogger logger, Exception? exception, string provider, ProviderState state, string problem);

    [LoggerMessage(EventId = 15003, Level = LogLevel.Warning, Message = "The host stopped waiting for provider '{Provider}' to stop. It goes on in the background until the SDK returned.")]
    public static partial void ProviderStopCanceled(this ILogger logger, string provider);
}
