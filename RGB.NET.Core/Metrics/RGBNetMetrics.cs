using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;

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

    #endregion

    #region Properties & Fields

    // from 100 µs to 250 ms, frames and writes are mostly in the lower milliseconds
    private static readonly InstrumentAdvice<double> DURATION_ADVICE = new() { HistogramBucketBoundaries = [0.0001, 0.00025, 0.0005, 0.001, 0.0025, 0.005, 0.01, 0.025, 0.05, 0.1, 0.25] };

    internal static readonly Meter METER = new(METER_NAME, typeof(RGBNetMetrics).Assembly.GetName().Version?.ToString());

    internal static readonly Histogram<double> FRAME_DURATION = METER.CreateHistogram<double>("rgbnet.frame.duration", "s", "The time a frame of a surface takes, its events, renderers and commit included.", null, DURATION_ADVICE);

    internal static readonly Histogram<double> RENDER_DURATION = METER.CreateHistogram<double>("rgbnet.render.duration", "s", "The time a renderer takes in a frame.", null, DURATION_ADVICE);

    internal static readonly Counter<long> RENDER_FAILURES = METER.CreateCounter<long>("rgbnet.render.failures", "{failure}", "The number of times a renderer threw in a frame.");

    internal static readonly Counter<long> FRAMES_SKIPPED = METER.CreateCounter<long>("rgbnet.frames.skipped", "{frame}", "The number of frames a trigger skipped because it fell behind.");

    #endregion

    #region Methods

    internal static void RecordFrame(TimeSpan duration) => FRAME_DURATION.Record(duration.TotalSeconds);

    internal static void RecordRender(ISurfaceRenderer renderer, TimeSpan duration)
        => RENDER_DURATION.Record(duration.TotalSeconds, new KeyValuePair<string, object?>(TAG_RENDERER, renderer.GetType().Name));

    internal static void CountRenderFailure(ISurfaceRenderer renderer)
        => RENDER_FAILURES.Add(1, new KeyValuePair<string, object?>(TAG_RENDERER, renderer.GetType().Name));

    internal static void CountSkippedFrames(long count)
        => FRAMES_SKIPPED.Add(count, new KeyValuePair<string, object?>(TAG_TRIGGER, nameof(TimerUpdateTrigger)));

    #endregion
}
