using System;
using Microsoft.Extensions.Logging;

namespace RGB.NET.Core;

internal static partial class Log
{
    [LoggerMessage(EventId = 1000, Level = LogLevel.Error, Message = "Renderer '{Renderer}' failed and was skipped for this frame ({Count} failures since the last report).")]
    public static partial void RendererFailed(this ILogger logger, Exception exception, string renderer, int count);

    [LoggerMessage(EventId = 1001, Level = LogLevel.Error, Message = "Committing device '{Device}' failed ({Count} failures since the last report).")]
    public static partial void DeviceCommitFailed(this ILogger logger, Exception exception, DeviceId device, int count);

    [LoggerMessage(EventId = 1002, Level = LogLevel.Error, Message = "A handler of '{Event}' failed ({Count} failures since the last report).")]
    public static partial void FrameHandlerFailed(this ILogger logger, Exception exception, string @event, int count);

    [LoggerMessage(EventId = 1003, Level = LogLevel.Error, Message = "A handler of '{Event}' failed.")]
    public static partial void SurfaceEventHandlerFailed(this ILogger logger, Exception exception, string @event);

    [LoggerMessage(EventId = 1010, Level = LogLevel.Error, Message = "The filter failed for device '{Device}'. It is not attached.")]
    public static partial void DeviceFilterFailed(this ILogger logger, Exception exception, DeviceId device);

    [LoggerMessage(EventId = 1011, Level = LogLevel.Error, Message = "Preparing device '{Device}' before it is attached failed. It is attached anyway.")]
    public static partial void DeviceAddingFailed(this ILogger logger, Exception exception, DeviceId device);
}
