using System;
using System.Threading;

namespace RGB.NET.Core.Provider;

/// <summary>
/// Represents the queue between the frame thread and the thread writing to a device.
/// </summary>
/// <remarks>
/// The frame thread stages changed colors, the update thread takes them and calls <see cref="Update"/> without holding the lock,
/// so a slow write never blocks a frame. If frames arrive faster than the device is written, the newest color per LED wins.
/// Only LEDs with a key are part of the queue.
/// </remarks>
/// <typeparam name="TKey">The type of the key the device uses to address its LEDs.</typeparam>
public abstract class UpdateQueue<TKey> : IUpdateLoopQueue, IDisposable
    where TKey : notnull
{
    #region Constants

    /// <summary>
    /// The resolution of devices with 8 bits per channel.
    /// </summary>
    public const int DEFAULT_COLOR_RESOLUTION = byte.MaxValue;

    /// <summary>
    /// The highest supported resolution, 16 bits per channel.
    /// </summary>
    public const int MAX_COLOR_RESOLUTION = ushort.MaxValue;

    #endregion

    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly DeviceUpdateLoop _loop;
    private SlotTable _table = new(0, [], []);
    private bool _isFlushPending;
    private bool _isRegistered;

    /// <summary>
    /// Gets a value indicating whether there are staged changes.
    /// </summary>
    internal bool HasPendingUpdate
    {
        get
        {
            lock (_lock)
                return Bitset.Any(_table.StagedDirty);
        }
    }

    /// <summary>
    /// Gets the number of steps between 0 and 1 the device can show per channel, for example 255 for 8 bits per channel.
    /// </summary>
    /// <remarks>
    /// Colors are rounded to these steps before they are compared with the last output, so changes the device can't show aren't sent.
    /// Multiplying a color handed to <see cref="Update"/> by this value and rounding it gives back the exact step.
    /// </remarks>
    public int ColorResolution { get; }

    /// <summary>
    /// Gets or sets the name used in logs.
    /// </summary>
    internal string Name { get; set; }

    /// <summary>
    /// Gets or sets the minimum time between two writes, <c>null</c> if only the limit of the loop applies.
    /// </summary>
    internal TimeSpan? MinUpdateInterval { get; set; }

    /// <summary>
    /// Gets the number of failed writes since the last successful one.
    /// </summary>
    internal int ConsecutiveFailures { get; private set; }

    /// <summary>
    /// Gets the number of all failed writes.
    /// </summary>
    internal long FailureCount { get; private set; }

    string IUpdateLoopQueue.Name => Name;
    TimeSpan? IUpdateLoopQueue.MinUpdateInterval => MinUpdateInterval;
    bool IUpdateLoopQueue.HasPendingUpdate => HasPendingUpdate;

    int IUpdateLoopQueue.ConsecutiveFailures
    {
        get => ConsecutiveFailures;
        set => ConsecutiveFailures = value;
    }

    long IUpdateLoopQueue.FailureCount
    {
        get => FailureCount;
        set => FailureCount = value;
    }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="UpdateQueue{TKey}"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue.</param>
    /// <param name="colorResolution">The number of steps between 0 and 1 the device can show per channel, from 1 to <see cref="MAX_COLOR_RESOLUTION"/>.</param>
    protected UpdateQueue(DeviceUpdateLoop loop, int colorResolution = DEFAULT_COLOR_RESOLUTION)
    {
        ArgumentNullException.ThrowIfNull(loop);
        ArgumentOutOfRangeException.ThrowIfLessThan(colorResolution, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(colorResolution, MAX_COLOR_RESOLUTION);

        this._loop = loop;
        this.ColorResolution = colorResolution;
        this.Name = GetType().Name;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Writes the specified batch to the device.
    /// </summary>
    /// <remarks>
    /// Called from the update thread. Exceptions are treated like <see cref="UpdateResult.Retry"/>.
    /// </remarks>
    /// <param name="batch">The batch to write.</param>
    /// <returns>The result of the write.</returns>
    protected abstract UpdateResult Update(in UpdateBatch<TKey> batch);

    /// <summary>
    /// Called when the device got a new transport, for example after it was plugged in again. The next batch is a flush.
    /// </summary>
    protected virtual void OnRebind() { }

    /// <summary>
    /// Sets the LEDs that can be sent. All staged changes are dropped.
    /// The first call adds the queue to its loop.
    /// </summary>
    /// <param name="slotCount">The number of slots of the device.</param>
    /// <param name="slots">The slots of the LEDs that can be sent in ascending order.</param>
    /// <param name="keys">The keys of the LEDs in the order of <paramref name="slots"/>.</param>
    internal void Configure(int slotCount, ReadOnlySpan<int> slots, ReadOnlySpan<TKey> keys)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(slotCount);
        if (slots.Length != keys.Length) throw new ArgumentException("Slots and keys need to have the same length.", nameof(keys));

        for (int i = 0; i < slots.Length; i++)
        {
            if ((slots[i] < 0) || (slots[i] >= slotCount)) throw new ArgumentOutOfRangeException(nameof(slots), $"The slot {slots[i]} is outside of the device.");
            if ((i > 0) && (slots[i] <= slots[i - 1])) throw new ArgumentException("Slots need to be in ascending order without duplicates.", nameof(slots));
        }

        SlotTable table = new(slotCount, slots, keys);
        lock (_lock)
        {
            _table = table;
            _isFlushPending = false;

            if (_isRegistered) return;
            _isRegistered = true;
        }

        _loop.Register(this);
    }

    /// <summary>
    /// Tells the loop that there are staged changes.
    /// </summary>
    internal void Signal() => _loop.Signal();

    /// <summary>
    /// Stages the changed colors.
    /// </summary>
    /// <param name="colors">The output colors of all slots of the device.</param>
    /// <param name="changedSlots">The bitset of the slots that changed.</param>
    internal void Stage(ReadOnlySpan<Color> colors, ReadOnlySpan<ulong> changedSlots)
    {
        lock (_lock)
        {
            SlotTable table = _table;

            // a frame that raced a reconfiguration, the next one stages everything anyway
            if (colors.Length != table.Entries.Length) return;

            foreach (int slot in Bitset.Enumerate(changedSlots))
            {
                int entry = table.Entries[slot];
                if (entry < 0) continue;

                table.Staged[entry] = colors[slot];
                Bitset.Set(table.StagedDirty, entry);
            }
        }
    }

    /// <summary>
    /// Stages the colors of all slots. The next batch is a flush.
    /// </summary>
    /// <param name="colors">The output colors of all slots of the device.</param>
    internal void StageAll(ReadOnlySpan<Color> colors)
    {
        lock (_lock)
        {
            SlotTable table = _table;
            if (colors.Length != table.Entries.Length) return;

            for (int entry = 0; entry < table.Slots.Length; entry++)
                table.Staged[entry] = colors[table.Slots[entry]];

            MarkAllDirty(table);
        }
    }

    /// <summary>
    /// Sends the latest colors of all LEDs again with the next batch.
    /// </summary>
    internal void RequestFlush()
    {
        lock (_lock)
            MarkAllDirty(_table);
    }

    /// <summary>
    /// Tells the queue that the device got a new transport. The next batch is a flush.
    /// </summary>
    internal void Rebind()
    {
        OnRebind();
        RequestFlush();
    }

    UpdateResult IUpdateLoopQueue.Process(bool isHeartbeat) => Process(isHeartbeat);

    /// <summary>
    /// Takes the staged changes and writes them to the device.
    /// </summary>
    /// <remarks>
    /// Must only be called by one thread at a time. Nothing is written if there are no changes and it's no heartbeat.
    /// If the write fails the changes are kept for the next call.
    /// </remarks>
    /// <param name="isHeartbeat">A value indicating whether the batch is a keep-alive.</param>
    /// <returns>The result of the write.</returns>
    internal UpdateResult Process(bool isHeartbeat)
    {
        SlotTable table;
        bool isFlush;
        lock (_lock)
        {
            table = _table;
            if (!Bitset.Any(table.StagedDirty) && !isHeartbeat) return UpdateResult.Ok;

            isFlush = _isFlushPending;
            _isFlushPending = false;

            foreach (int entry in Bitset.Enumerate(table.StagedDirty))
                table.Colors[entry] = table.Staged[entry];

            (table.StagedDirty, table.WorkingDirty) = (table.WorkingDirty, table.StagedDirty);
        }

        int count = 0;
        foreach (int entry in Bitset.Enumerate(table.WorkingDirty))
            table.Changed[count++] = new LedUpdate<TKey>(table.Slots[entry], table.Keys[entry], table.Colors[entry]);

        UpdateResult result;
        try
        {
            result = Update(new UpdateBatch<TKey>(table.Changed.AsSpan(0, count), table.Keys, table.Colors, isFlush, isHeartbeat));
        }
        catch
        {
            Restore(table, isFlush);
            throw;
        }

        if (result == UpdateResult.Ok)
            table.WorkingDirty.AsSpan().Clear();
        else
            Restore(table, isFlush);

        return result;
    }

    private void Restore(SlotTable table, bool isFlush)
    {
        lock (_lock)
        {
            // a reconfigured queue starts over, the old changes don't apply anymore
            if (table == _table)
            {
                Bitset.Or(table.StagedDirty, table.WorkingDirty);
                _isFlushPending |= isFlush;
            }

            table.WorkingDirty.AsSpan().Clear();
        }
    }

    private void MarkAllDirty(SlotTable table)
    {
        Bitset.SetAll(table.StagedDirty, table.Slots.Length);
        _isFlushPending = true;
    }

    /// <summary>
    /// Removes the queue from its loop and releases its resources. A running write is finished first.
    /// </summary>
    public void Dispose()
    {
        _loop.Unregister(this);
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Releases the resources of the queue. Called after the queue was removed from its loop, so it's no longer written.
    /// </summary>
    /// <param name="disposing"><c>true</c> if called from <see cref="Dispose()"/>.</param>
    protected virtual void Dispose(bool disposing) { }

    #endregion

    private sealed class SlotTable
    {
        #region Properties & Fields

        public readonly int[] Slots;
        public readonly int[] Entries;
        public readonly TKey[] Keys;
        public readonly Color[] Staged;
        public readonly Color[] Colors;
        public readonly LedUpdate<TKey>[] Changed;
        public ulong[] StagedDirty;
        public ulong[] WorkingDirty;

        #endregion

        #region Constructors

        public SlotTable(int slotCount, ReadOnlySpan<int> slots, ReadOnlySpan<TKey> keys)
        {
            this.Slots = [.. slots];
            this.Keys = [.. keys];
            this.Entries = new int[slotCount];
            this.Staged = new Color[slots.Length];
            this.Colors = new Color[slots.Length];
            this.Changed = new LedUpdate<TKey>[slots.Length];
            this.StagedDirty = new ulong[Bitset.GetWordCount(slots.Length)];
            this.WorkingDirty = new ulong[StagedDirty.Length];

            Entries.AsSpan().Fill(-1);
            for (int entry = 0; entry < Slots.Length; entry++)
                Entries[Slots[entry]] = entry;
        }

        #endregion
    }
}
