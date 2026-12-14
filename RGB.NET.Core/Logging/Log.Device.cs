using System;
using Microsoft.Extensions.Logging;

namespace RGB.NET.Core;

internal static partial class Log
{
    [LoggerMessage(EventId = 3000, Level = LogLevel.Debug, Message = "Update loop '{Loop}' started.")]
    public static partial void UpdateLoopStarted(this ILogger logger, string loop);

    [LoggerMessage(EventId = 3001, Level = LogLevel.Debug, Message = "Update loop '{Loop}' stopped.")]
    public static partial void UpdateLoopStopped(this ILogger logger, string loop);

    [LoggerMessage(EventId = 3002, Level = LogLevel.Warning, Message = "Update loop '{Loop}' did not stop within {Timeout}. Devices might still be written after dispose.")]
    public static partial void UpdateLoopStopTimedOut(this ILogger logger, string loop, TimeSpan timeout);

    [LoggerMessage(EventId = 3003, Level = LogLevel.Error, Message = "Update loop '{Loop}' failed unexpectedly and continues.")]
    public static partial void UpdateLoopFailed(this ILogger logger, Exception exception, string loop);

    [LoggerMessage(EventId = 3004, Level = LogLevel.Critical, Message = "The thread of update loop '{Loop}' failed unexpectedly and exited. The next write starts a new one.")]
    public static partial void UpdateLoopThreadFailed(this ILogger logger, Exception exception, string loop);

    [LoggerMessage(EventId = 3010, Level = LogLevel.Warning, Message = "Failed to write '{Queue}' on update loop '{Loop}' ({Result}). Further failures are counted until it recovers.")]
    public static partial void QueueUpdateFailed(this ILogger logger, string loop, string queue, Provider.UpdateResult result);

    [LoggerMessage(EventId = 3011, Level = LogLevel.Error, Message = "Failed to write '{Queue}' on update loop '{Loop}'. Further failures are counted until it recovers.")]
    public static partial void QueueUpdateThrew(this ILogger logger, Exception exception, string loop, string queue);

    [LoggerMessage(EventId = 3012, Level = LogLevel.Information, Message = "Writing '{Queue}' on update loop '{Loop}' recovered after {Failures} failed attempts.")]
    public static partial void QueueUpdateRecovered(this ILogger logger, string loop, string queue, int failures);

    [LoggerMessage(EventId = 3013, Level = LogLevel.Error, Message = "Failed to complete an update pass on update loop '{Loop}'. Further failures are counted until it recovers.")]
    public static partial void UpdatePassThrew(this ILogger logger, Exception exception, string loop);

    [LoggerMessage(EventId = 3014, Level = LogLevel.Information, Message = "Completing an update pass on update loop '{Loop}' recovered after {Failures} failed attempts.")]
    public static partial void UpdatePassRecovered(this ILogger logger, string loop, int failures);

    [LoggerMessage(EventId = 3015, Level = LogLevel.Warning, Message = "Failed to complete an update pass on update loop '{Loop}' ({Result}). Further failures are counted until it recovers.")]
    public static partial void UpdatePassFailed(this ILogger logger, string loop, Provider.UpdateResult result);
}
