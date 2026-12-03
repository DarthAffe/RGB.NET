using System;
using Microsoft.Extensions.Logging;

namespace RGB.NET.Core;

internal static partial class Log
{
    [LoggerMessage(EventId = 1500, Level = LogLevel.Error, Message = "Update trigger '{Trigger}' failed to request an update and continues.")]
    public static partial void UpdateTriggerFailed(this ILogger logger, Exception exception, string trigger);

    [LoggerMessage(EventId = 1501, Level = LogLevel.Warning, Message = "Update trigger '{Trigger}' did not stop within {Timeout}. Updates might still be requested after dispose.")]
    public static partial void UpdateTriggerStopTimedOut(this ILogger logger, string trigger, TimeSpan timeout);
}
