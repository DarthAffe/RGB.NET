using System;
using Microsoft.Extensions.Logging;

namespace RGB.NET.Core;

internal static partial class Log
{
    [LoggerMessage(EventId = 1500, Level = LogLevel.Error, Message = "Update trigger '{Trigger}' failed to request an update and continues.")]
    public static partial void UpdateTriggerFailed(this ILogger logger, Exception exception, string trigger);

    [LoggerMessage(EventId = 1501, Level = LogLevel.Warning, Message = "Update trigger '{Trigger}' did not stop within {Timeout}. Updates might still be requested after dispose.")]
    public static partial void UpdateTriggerStopTimedOut(this ILogger logger, string trigger, TimeSpan timeout);

    [LoggerMessage(EventId = 1502, Level = LogLevel.Critical, Message = "The thread of update trigger '{Trigger}' failed unexpectedly and exited. No updates are requested until it is started again.")]
    public static partial void UpdateTriggerThreadFailed(this ILogger logger, Exception exception, string trigger);
}
