using System;
using Microsoft.Extensions.Logging;

namespace RGB.NET.Core;

internal static partial class Log
{
    [LoggerMessage(EventId = 2000, Level = LogLevel.Debug, Message = "Provider '{Provider}' is starting.")]
    public static partial void ProviderStarting(this ILogger logger, string provider);

    [LoggerMessage(EventId = 2001, Level = LogLevel.Debug, Message = "Provider '{Provider}' stopped.")]
    public static partial void ProviderStopped(this ILogger logger, string provider);

    [LoggerMessage(EventId = 2002, Level = LogLevel.Warning, Message = "Provider '{Provider}' did not find its devices within {Timeout}. It keeps trying in the background.")]
    public static partial void ProviderStartTimedOut(this ILogger logger, string provider, TimeSpan timeout);

    [LoggerMessage(EventId = 2003, Level = LogLevel.Warning, Message = "Provider '{Provider}' did not stop within {Timeout}. Devices might still be written after dispose.")]
    public static partial void ProviderDisposeTimedOut(this ILogger logger, string provider, TimeSpan timeout);

    [LoggerMessage(EventId = 2004, Level = LogLevel.Error, Message = "Provider '{Provider}' failed unexpectedly and stopped working.")]
    public static partial void ProviderFailed(this ILogger logger, Exception exception, string provider);

    [LoggerMessage(EventId = 2005, Level = LogLevel.Warning, Message = "Provider '{Provider}' skipped a definition with an invalid '{Property}': {Problem}")]
    public static partial void ProviderDefinitionSkipped(this ILogger logger, string provider, string property, string problem);

    [LoggerMessage(EventId = 2010, Level = LogLevel.Information, Message = "Provider '{Provider}' connected its session.")]
    public static partial void SessionConnected(this ILogger logger, string provider);

    [LoggerMessage(EventId = 2011, Level = LogLevel.Warning, Message = "Provider '{Provider}' failed to connect its session ({Kind}). Further failures are counted until it connects.")]
    public static partial void SessionConnectFailed(this ILogger logger, Exception exception, string provider, ProviderProblemKind kind);

    [LoggerMessage(EventId = 2012, Level = LogLevel.Debug, Message = "Provider '{Provider}' still fails to connect its session ({Failures} failures in a row).")]
    public static partial void SessionConnectFailedAgain(this ILogger logger, Exception exception, string provider, int failures);

    [LoggerMessage(EventId = 2013, Level = LogLevel.Debug, Message = "Provider '{Provider}' connects its session again in {Delay}.")]
    public static partial void SessionRetryScheduled(this ILogger logger, string provider, TimeSpan delay);

    [LoggerMessage(EventId = 2014, Level = LogLevel.Warning, Message = "Provider '{Provider}' lost its session.")]
    public static partial void SessionLost(this ILogger logger, Exception? exception, string provider);

    [LoggerMessage(EventId = 2015, Level = LogLevel.Warning, Message = "Provider '{Provider}' failed to disconnect its session.")]
    public static partial void SessionDisconnectFailed(this ILogger logger, Exception exception, string provider);

    [LoggerMessage(EventId = 2020, Level = LogLevel.Error, Message = "The device watcher of provider '{Provider}' failed.")]
    public static partial void WatcherFailed(this ILogger logger, Exception exception, string provider);

    [LoggerMessage(EventId = 2022, Level = LogLevel.Debug, Message = "The device watcher of provider '{Provider}' still fails before its first snapshot ({Failures} failures in a row).")]
    public static partial void WatcherFailedAgain(this ILogger logger, Exception exception, string provider, int failures);

    [LoggerMessage(EventId = 2021, Level = LogLevel.Warning, Message = "The device watcher of provider '{Provider}' failed to dispose.")]
    public static partial void WatcherDisposeFailed(this ILogger logger, Exception exception, string provider);

    [LoggerMessage(EventId = 2030, Level = LogLevel.Information, Message = "Provider '{Provider}' added device '{Device}'.")]
    public static partial void DeviceAdded(this ILogger logger, string provider, DeviceId device);

    [LoggerMessage(EventId = 2031, Level = LogLevel.Error, Message = "Provider '{Provider}' failed to create device '{Device}'. It is tried again whenever it is reported, further failures are counted until it is created or departs.")]
    public static partial void DeviceCreateFailed(this ILogger logger, Exception exception, string provider, DeviceId device);

    [LoggerMessage(EventId = 2037, Level = LogLevel.Debug, Message = "Provider '{Provider}' still fails to create device '{Device}' ({Failures} failures in a row).")]
    public static partial void DeviceCreateFailedAgain(this ILogger logger, Exception exception, string provider, DeviceId device, int failures);

    [LoggerMessage(EventId = 2038, Level = LogLevel.Warning, Message = "Provider '{Provider}' reported device '{Device}' more than once in one snapshot. Only the first is used, two devices with the same id need a provider fix.")]
    public static partial void DuplicateDeviceId(this ILogger logger, string provider, DeviceId device);

    [LoggerMessage(EventId = 2039, Level = LogLevel.Debug, Message = "Provider '{Provider}' connects device '{Device}' again in {Delay} ({Failures} failures in a row).")]
    public static partial void DeviceReconnectDelayed(this ILogger logger, string provider, DeviceId device, TimeSpan delay, int failures);

    [LoggerMessage(EventId = 2032, Level = LogLevel.Warning, Message = "Provider '{Provider}' failed to dispose device '{Device}'.")]
    public static partial void DeviceDisposeFailed(this ILogger logger, Exception exception, string provider, DeviceId device);

    [LoggerMessage(EventId = 2033, Level = LogLevel.Information, Message = "Provider '{Provider}' disconnected device '{Device}' ({Reason}).")]
    public static partial void DeviceDisconnected(this ILogger logger, Exception? exception, string provider, DeviceId device, ConnectionChangeReason reason);

    [LoggerMessage(EventId = 2034, Level = LogLevel.Information, Message = "Provider '{Provider}' connected device '{Device}' again ({Reason}).")]
    public static partial void DeviceReconnected(this ILogger logger, string provider, DeviceId device, ConnectionChangeReason reason);

    [LoggerMessage(EventId = 2035, Level = LogLevel.Information, Message = "Provider '{Provider}' removed device '{Device}'.")]
    public static partial void DeviceRemoved(this ILogger logger, string provider, DeviceId device);

    [LoggerMessage(EventId = 2036, Level = LogLevel.Error, Message = "Provider '{Provider}' failed to rebind device '{Device}'. It stays disconnected, further failures are counted until it is written again or departs.")]
    public static partial void DeviceRebindFailed(this ILogger logger, Exception exception, string provider, DeviceId device);

    [LoggerMessage(EventId = 2042, Level = LogLevel.Debug, Message = "Provider '{Provider}' still fails to rebind device '{Device}' ({Failures} failures in a row).")]
    public static partial void DeviceRebindFailedAgain(this ILogger logger, Exception exception, string provider, DeviceId device, int failures);

    [LoggerMessage(EventId = 2050, Level = LogLevel.Information, Message = "Provider '{Provider}' released the control over its devices.")]
    public static partial void ControlReleased(this ILogger logger, string provider);

    [LoggerMessage(EventId = 2051, Level = LogLevel.Information, Message = "Provider '{Provider}' took back the control over its devices.")]
    public static partial void ControlResumed(this ILogger logger, string provider);

    [LoggerMessage(EventId = 2052, Level = LogLevel.Warning, Message = "Provider '{Provider}' failed to release the control again after its session reconnected.")]
    public static partial void ControlReleaseFailed(this ILogger logger, Exception exception, string provider);

    [LoggerMessage(EventId = 2040, Level = LogLevel.Error, Message = "A handler of '{Event}' of provider '{Provider}' failed.")]
    public static partial void ProviderEventHandlerFailed(this ILogger logger, Exception exception, string provider, string @event);

    [LoggerMessage(EventId = 2041, Level = LogLevel.Error, Message = "Provider '{Provider}' failed to apply a device change and continues.")]
    public static partial void ReconcileFailed(this ILogger logger, Exception exception, string provider);

    [LoggerMessage(EventId = 2060, Level = LogLevel.Information, Message = "Provider '{Provider}' loaded the native library '{Path}'.")]
    public static partial void NativeLibraryLoaded(this ILogger logger, string provider, string path);

    [LoggerMessage(EventId = 2061, Level = LogLevel.Debug, Message = "Provider '{Provider}' freed the native library '{Path}'.")]
    public static partial void NativeLibraryFreed(this ILogger logger, string provider, string path);

    [LoggerMessage(EventId = 2062, Level = LogLevel.Debug, Message = "Provider '{Provider}' keeps the native library '{Path}' loaded until the process exits.")]
    public static partial void NativeLibraryKeptLoaded(this ILogger logger, string provider, string path);
}
