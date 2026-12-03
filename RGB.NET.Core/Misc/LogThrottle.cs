using System;
using System.Collections.Generic;
using System.Threading;

namespace RGB.NET.Core;

/// <summary>
/// Limits how often failures of the same source are logged.
/// </summary>
/// <remarks>
/// The first one is logged right away, then at most one per interval with the number of failures in between.
/// </remarks>
internal sealed class LogThrottle
{
    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _interval;
    private readonly Dictionary<object, Entry> _entries = new(ReferenceEqualityComparer.Instance);

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="LogThrottle"/> class.
    /// </summary>
    /// <param name="timeProvider">The time provider the interval is based on.</param>
    /// <param name="interval">The minimum time between two logs of the same source.</param>
    public LogThrottle(TimeProvider timeProvider, TimeSpan interval)
    {
        this._timeProvider = timeProvider;
        this._interval = interval;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Counts a failure of the specified source.
    /// </summary>
    /// <param name="source">The source that failed.</param>
    /// <param name="count">The number of failures since the last log, including this one.</param>
    /// <returns><c>true</c> if the failure should be logged now; otherwise, <c>false</c>.</returns>
    public bool Hit(object source, out int count)
    {
        long now = _timeProvider.GetTimestamp();
        lock (_lock)
        {
            if (!_entries.TryGetValue(source, out Entry? entry))
            {
                _entries[source] = new Entry { LastLog = now };
                count = 1;
                return true;
            }

            entry.Count++;
            if (_timeProvider.GetElapsedTime(entry.LastLog, now) < _interval)
            {
                count = 0;
                return false;
            }

            count = entry.Count;
            entry.Count = 0;
            entry.LastLog = now;
            return true;
        }
    }

    /// <summary>
    /// Forgets the failures of the specified source.
    /// </summary>
    /// <param name="source">The source to forget.</param>
    public void Forget(object source)
    {
        lock (_lock)
            _entries.Remove(source);
    }

    #endregion

    private sealed class Entry
    {
        public long LastLog;
        public int Count;
    }
}
