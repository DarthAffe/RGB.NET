using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using System.Reflection;
using RGB.NET.Core.Provider;

namespace RGB.NET.Core;

/// <summary>
/// Contains the name of the meter RGB.NET reports its metrics with.
/// </summary>
/// <remarks>
/// Measurements are only taken while a listener is attached, for example <c>dotnet-counters monitor --counters RGB.NET</c>
/// or OpenTelemetry with <c>AddMeter(RGBNetMetrics.METER_NAME)</c>. Durations are in seconds.
/// </remarks>
public static class RGBNetMetrics
{
    #region Constants

    /// <summary>
    /// The name of the meter.
    /// </summary>
    public const string METER_NAME = "RGB.NET";

    private const string TAG_RENDERER = "renderer";
    private const string TAG_TRIGGER = "trigger";
    private const string TAG_PROVIDER = "provider";
    private const string TAG_DEVICE = "device";
    private const string TAG_RESULT = "result";
    private const string TAG_REASON = "reason";

    #endregion

    #region Properties & Fields

    // 100 µs to 250 ms, frames and writes are mostly in the lower milliseconds
    private static readonly InstrumentAdvice<double> DURATION_ADVICE = new() { HistogramBucketBoundaries = [0.0001, 0.00025, 0.0005, 0.001, 0.0025, 0.005, 0.01, 0.025, 0.05, 0.1, 0.25] };

    internal static readonly Meter METER = new(METER_NAME, GetVersion());

    internal static readonly Histogram<double> FRAME_DURATION = METER.CreateHistogram<double>("rgbnet.frame.duration", "s", "The time a frame of a surface takes, its events, renderers and commit included.", null, DURATION_ADVICE);

    internal static readonly Histogram<double> RENDER_DURATION = METER.CreateHistogram<double>("rgbnet.render.duration", "s", "The time a renderer takes in a frame.", null, DURATION_ADVICE);

    internal static readonly Counter<long> RENDER_FAILURES = METER.CreateCounter<long>("rgbnet.render.failures", "{failure}", "The number of times a renderer threw in a frame.");

    internal static readonly Counter<long> FRAMES_SKIPPED = METER.CreateCounter<long>("rgbnet.frames.skipped", "{frame}", "The number of frames a trigger skipped because it fell behind.");

    internal static readonly Counter<long> DEVICE_WRITES = METER.CreateCounter<long>("rgbnet.device.writes", "{write}", "The number of batches handed to a device, failed ones and heartbeats included.");

    internal static readonly Histogram<double> WRITE_DURATION = METER.CreateHistogram<double>("rgbnet.device.write.duration", "s", "The time a device takes to accept a batch. A flush a provider does once per pass of its update loop is not included.", null, DURATION_ADVICE);

    internal static readonly Counter<long> WRITE_FAILURES = METER.CreateCounter<long>("rgbnet.device.write.failures", "{failure}", "The number of failed writes to a device, a failed pass counts for every device written in it.");

    internal static readonly Counter<long> LEDS_SENT = METER.CreateCounter<long>("rgbnet.device.leds.sent", "{led}", "The number of LEDs handed to devices.");

    internal static readonly Counter<long> CONNECTION_CHANGES = METER.CreateCounter<long>("rgbnet.device.connection.changes", "{change}", "The number of times the connection state of a device changed.");

    #endregion

    #region Methods

    // Package version without the commit the build appends after '+'
    private static string? GetVersion()
    {
        string? version = typeof(RGBNetMetrics).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (version == null) return null;

        int metadataStart = version.IndexOf('+');
        return metadataStart >= 0 ? version[..metadataStart] : version;
    }

    internal static void RecordFrame(TimeSpan duration) => FRAME_DURATION.Record(duration.TotalSeconds);

    internal static void RecordRender(ISurfaceRenderer renderer, TimeSpan duration)
        => RENDER_DURATION.Record(duration.TotalSeconds, new KeyValuePair<string, object?>(TAG_RENDERER, renderer.GetType().Name));

    internal static void CountRenderFailure(ISurfaceRenderer renderer)
        => RENDER_FAILURES.Add(1, new KeyValuePair<string, object?>(TAG_RENDERER, renderer.GetType().Name));

    internal static void CountSkippedFrames(long count)
        => FRAMES_SKIPPED.Add(count, new KeyValuePair<string, object?>(TAG_TRIGGER, nameof(TimerUpdateTrigger)));

    internal static void CountWrite(UpdateQueue queue, int ledCount)
    {
        string? provider = queue.Device?.Id.Provider;
        if (DEVICE_WRITES.Enabled)
            DEVICE_WRITES.Add(1, new KeyValuePair<string, object?>(TAG_PROVIDER, provider), new KeyValuePair<string, object?>(TAG_DEVICE, queue.Name));

        if ((ledCount > 0) && LEDS_SENT.Enabled)
            LEDS_SENT.Add(ledCount, new KeyValuePair<string, object?>(TAG_PROVIDER, provider), new KeyValuePair<string, object?>(TAG_DEVICE, queue.Name));
    }

    internal static void RecordWrite(UpdateQueue queue, TimeSpan duration)
        => WRITE_DURATION.Record(duration.TotalSeconds, new KeyValuePair<string, object?>(TAG_PROVIDER, queue.Device?.Id.Provider), new KeyValuePair<string, object?>(TAG_DEVICE, queue.Name));

    internal static void CountWriteFailure(UpdateQueue queue, UpdateResult result, bool hasThrown)
    {
        if (!WRITE_FAILURES.Enabled) return;

        WRITE_FAILURES.Add(1, new KeyValuePair<string, object?>(TAG_PROVIDER, queue.Device?.Id.Provider),
                           new KeyValuePair<string, object?>(TAG_DEVICE, queue.Name),
                           new KeyValuePair<string, object?>(TAG_RESULT, hasThrown ? "Exception" : GetName(result)));
    }

    internal static void CountConnectionChange(UpdateQueue queue, ConnectionChangeReason reason)
    {
        if (!CONNECTION_CHANGES.Enabled) return;

        CONNECTION_CHANGES.Add(1, new KeyValuePair<string, object?>(TAG_PROVIDER, queue.Device?.Id.Provider),
                               new KeyValuePair<string, object?>(TAG_DEVICE, queue.Name),
                               new KeyValuePair<string, object?>(TAG_REASON, GetName(reason)));
    }

    // Literals, ToString would box the enum
    private static string GetName(UpdateResult result)
        => result switch
        {
            UpdateResult.Ok => nameof(UpdateResult.Ok),
            UpdateResult.Retry => nameof(UpdateResult.Retry),
            UpdateResult.DeviceGone => nameof(UpdateResult.DeviceGone),
            UpdateResult.SessionLost => nameof(UpdateResult.SessionLost),
            _ => "Unknown"
        };

    private static string GetName(ConnectionChangeReason reason)
        => reason switch
        {
            ConnectionChangeReason.Departed => nameof(ConnectionChangeReason.Departed),
            ConnectionChangeReason.WriteFailures => nameof(ConnectionChangeReason.WriteFailures),
            ConnectionChangeReason.SessionLost => nameof(ConnectionChangeReason.SessionLost),
            ConnectionChangeReason.SessionRestored => nameof(ConnectionChangeReason.SessionRestored),
            ConnectionChangeReason.Rebound => nameof(ConnectionChangeReason.Rebound),
            ConnectionChangeReason.ControlReleased => nameof(ConnectionChangeReason.ControlReleased),
            ConnectionChangeReason.ControlResumed => nameof(ConnectionChangeReason.ControlResumed),
            ConnectionChangeReason.Removed => nameof(ConnectionChangeReason.Removed),
            _ => "Unknown"
        };

    #endregion
}
