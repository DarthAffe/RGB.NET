using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using System.Linq;
using System.Runtime.CompilerServices;
using RGB.NET.Core;

namespace RGB.NET.Integration.Tests;

/// <summary>
/// Records the measurements of the RGB.NET meter while it is alive.
/// </summary>
/// <remarks>
/// The meter is static, so measurements of other tests can show up. Filter them by a tag or the thread that recorded them.
/// </remarks>
internal sealed class TestMeterListener : IDisposable
{
    private readonly MeterListener _listener = new();

    public ConcurrentQueue<Instrument> Instruments { get; } = new();
    public ConcurrentQueue<Measurement> Measurements { get; } = new();

    public TestMeterListener()
    {
        // the instruments exist from here on, so all of them are published on start
        RuntimeHelpers.RunClassConstructor(typeof(RGBNetMetrics).TypeHandle);

        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name != RGBNetMetrics.METER_NAME) return;

            Instruments.Enqueue(instrument);
            listener.EnableMeasurementEvents(instrument);
        };
        _listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) => Record(instrument, value, tags));
        _listener.SetMeasurementEventCallback<double>((instrument, value, tags, _) => Record(instrument, value, tags));
        _listener.Start();
    }

    private void Record(Instrument instrument, double value, ReadOnlySpan<KeyValuePair<string, object>> tags)
        => Measurements.Enqueue(new Measurement(instrument.Name, value, tags.ToArray().ToDictionary(x => x.Key, x => x.Value), Environment.CurrentManagedThreadId));

    /// <summary>
    /// Gets the measurements of the instrument recorded on the specified thread, the current one by default.
    /// </summary>
    public Measurement[] OnThread(string instrument, int? threadId = null)
    {
        int thread = threadId ?? Environment.CurrentManagedThreadId;
        return [.. Measurements.Where(x => (x.Instrument == instrument) && (x.ThreadId == thread))];
    }

    /// <summary>
    /// Gets the measurements of the instrument with the specified tag.
    /// </summary>
    public Measurement[] Tagged(string instrument, string tag, string value)
        => [.. Measurements.Where(x => (x.Instrument == instrument) && x.Tags.TryGetValue(tag, out object tagValue) && Equals(tagValue, value))];

    public void Dispose() => _listener.Dispose();

    public sealed record Measurement(string Instrument, double Value, IReadOnlyDictionary<string, object> Tags, int ThreadId);
}
