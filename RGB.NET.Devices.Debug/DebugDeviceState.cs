using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Debug;

/// <summary>
/// Represents the simulated hardware behind a device id.
/// </summary>
/// <remarks>
/// It outlives the devices. Writes and failures carry over a rebind or replace.
/// </remarks>
internal sealed class DebugDeviceState
{
    #region Properties & Fields

    private readonly Lock _lock = new();

    private readonly bool _recordWrites;
    private readonly List<RecordedWrite> _writes = [];
    private int _writeNumber;

    private int _failures;
    private UpdateResult _failureResult;

    #endregion

    #region Constructors

    public DebugDeviceState(bool recordWrites)
    {
        this._recordWrites = recordWrites;
    }

    #endregion

    #region Methods

    public UpdateResult Write(in UpdateBatch<LedId> batch)
    {
        lock (_lock)
        {
            if (_failures > 0)
            {
                _failures--;
                return _failureResult;
            }

            if (!_recordWrites || batch.Changed.IsEmpty) return UpdateResult.Ok;

            _writeNumber++;
            foreach (LedUpdate<LedId> update in batch.Changed)
                _writes.Add(new RecordedWrite(_writeNumber, update.Slot, update.Color.ToColorBGRA()));
        }

        return UpdateResult.Ok;
    }

    public void FailNextWrites(int count, UpdateResult result)
    {
        lock (_lock)
        {
            _failures = count;
            _failureResult = result;
        }
    }

    public ImmutableArray<RecordedWrite> GetWrites()
    {
        lock (_lock)
            return [.. _writes];
    }

    public void ClearWrites()
    {
        lock (_lock)
        {
            _writes.Clear();
            _writeNumber = 0;
        }
    }

    #endregion
}
