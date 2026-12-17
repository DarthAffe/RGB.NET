using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Threading;
using System.Threading.Tasks;

namespace RGB.NET.Core.Provider;

/// <summary>
/// Represents the queue between the frame thread and the thread writing to a device.
/// </summary>
/// <remarks>
/// Queues derive from <see cref="UpdateQueue{TKey}"/>.
/// The frame thread commits the colors and marks the changed LEDs, the update thread takes them and writes them without holding the lock,
/// so a slow write never blocks a frame. If frames arrive faster than the device is written, the newest color per LED wins.
/// Only LEDs with a key are part of the queue.
/// The queue lives as long as its device. It is disposed after the device was removed from its provider.
/// </remarks>
public abstract class UpdateQueue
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

    private int _isDisposed;
    private int _isRebindPending;
    private long _takeCount;

    /// <summary>
    /// Gets the loop writing this queue.
    /// </summary>
    private protected DeviceUpdateLoop Loop { get; }

    /// <summary>
    /// Gets the number of steps between 0 and 1 the device can show per channel.
    /// </summary>
    /// <remarks>
    /// That is 255 for 8 bits per channel.
    /// Colors are rounded to these steps before they are compared with the last output, so changes the device cannot show are not sent.
    /// Multiplying a color handed to the device by this value and rounding it gives back the exact step.
    /// </remarks>
    public int ColorResolution { get; }

    /// <summary>
    /// Gets or sets the name used in logs.
    /// </summary>
    internal string Name { get; set; }

    /// <summary>
    /// Gets or sets the minimum time between two writes, <c>null</c> if only the limit of the loop applies.
    /// </summary>
    internal TimeSpan? MinUpdateInterval
    {
        get;
        set
        {
            field = value;
            Loop.Wake();
        }
    }

    /// <summary>
    /// Gets a bool indicating whether the queue is not written at the moment.
    /// </summary>
    /// <remarks>
    /// Commits still mark the changes.
    /// </remarks>
    internal bool IsPaused
    {
        get => Volatile.Read(ref field);
        private set => Volatile.Write(ref field, value);
    }

    /// <summary>
    /// Gets or sets the device written by this queue, <c>null</c> if it is not used by a device.
    /// </summary>
    internal RGBDevice? Device { get; set; }

    /// <summary>
    /// Gets a bool indicating whether there are changes to write.
    /// </summary>
    /// <remarks>
    /// A pending rebind counts as a change.
    /// </remarks>
    internal abstract bool HasPendingUpdate { get; }

    /// <summary>
    /// Gets the number of writes that took the pending changes.
    /// </summary>
    /// <remarks>
    /// Failed writes count as well, their changes are pending again after them.
    /// </remarks>
    internal long TakeCount => Volatile.Read(ref _takeCount);

    /// <summary>
    /// Gets a bool indicating whether the device got a new transport that <see cref="OnRebind"/> was not called for yet.
    /// </summary>
    private protected bool IsRebindPending => Volatile.Read(ref _isRebindPending) != 0;

    #endregion

    #region Constructors

    private protected UpdateQueue(DeviceUpdateLoop loop, int colorResolution)
    {
        ArgumentNullException.ThrowIfNull(loop);
        ArgumentOutOfRangeException.ThrowIfLessThan(colorResolution, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(colorResolution, MAX_COLOR_RESOLUTION);

        this.Loop = loop;
        this.ColorResolution = colorResolution;
        this.Name = GetType().Name;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Called when the device got a new transport.
    /// </summary>
    /// <remarks>
    /// It is called on the thread writing the queue, right before the next write, so it never runs during a write. The next batch is a flush.
    /// If it throws, the write counts as failed and it is called again before the next one.
    /// </remarks>
    protected virtual void OnRebind() { }

    /// <summary>
    /// Writes the colors that differ from the output to the output.
    /// </summary>
    /// <remarks>
    /// The colors are composited and rounded to the <see cref="ColorResolution"/> first. The output is always opaque.
    /// The LEDs that changed are written with the next batch.
    /// Over black, a color with an alpha below 1 has its red, green and blue multiplied by the alpha, so a transparent color turns the LED off.
    /// Over transparent, a color with an alpha above 0 keeps its red, green and blue. A transparent color does not drive the LED, its output is kept and nothing is sent.
    /// A LED that is driven for the first time is sent even if its output did not change, the device never got it.
    /// A negative or NaN alpha counts as 0, NaN in the output becomes 0.
    /// </remarks>
    /// <param name="colors">The new colors, one per slot.</param>
    /// <param name="output">The output colors the queue was configured with.</param>
    /// <param name="flush">A value indicating whether all LEDs need to be sent.</param>
    /// <param name="overBlack">A value indicating whether translucent colors are composited over black or over transparent. Flushes follow the last commit.</param>
    /// <returns>The number of slots whose output changed because of this commit, not counting the flush.</returns>
    internal abstract int Commit(ReadOnlySpan<Color> colors, Color[] output, bool flush, bool overBlack = true);

    /// <summary>
    /// Sends the latest colors of all LEDs again with the next batch.
    /// </summary>
    /// <remarks>
    /// If the last commit was over transparent, only the LEDs that were driven are sent.
    /// Before the first commit nothing is sent, the LEDs are left to the device.
    /// </remarks>
    internal abstract void RequestFlush();

    /// <summary>
    /// Takes the pending changes and writes them to the device.
    /// </summary>
    /// <remarks>
    /// Must only be called by one thread at a time. A pending rebind is applied first.
    /// Nothing is written before the first commit, not even a heartbeat, and nothing if there are no changes and it is no heartbeat.
    /// If the write fails the changes are kept for the next call.
    /// </remarks>
    /// <param name="isHeartbeat">A value indicating whether the batch is a keep-alive.</param>
    /// <returns>The result of the write, <c>null</c> if nothing was written.</returns>
    internal abstract UpdateResult? Process(bool isHeartbeat);

    /// <summary>
    /// Gets the take that writes everything committed so far.
    /// </summary>
    /// <remarks>
    /// That is the next one if changes are pending, otherwise the last one. It is written once <see cref="TakeCount"/> reached it and the write ended.
    /// </remarks>
    /// <returns>The number of the take.</returns>
    internal abstract long GetPendingTake();

    /// <summary>
    /// Counts a write that took the pending changes.
    /// </summary>
    /// <remarks>
    /// Only called by <see cref="Process"/>, under the same lock as <see cref="GetPendingTake"/>.
    /// </remarks>
    private protected void CountTake() => Volatile.Write(ref _takeCount, _takeCount + 1);

    /// <summary>
    /// Tells the loop that there are changes to write.
    /// </summary>
    internal void Signal() => Loop.Signal();

    /// <summary>
    /// Stops writing this queue.
    /// </summary>
    /// <remarks>
    /// A running write is not waited for, so a hanging device never blocks the caller.
    /// The SDK is not used by this queue anymore once <see cref="DeviceUpdateLoop.WaitForPassAsync"/> of the loop completed.
    /// </remarks>
    internal void Pause()
    {
        IsPaused = true;
        Loop.ReleasePendingWrites(this);
    }

    /// <summary>
    /// Gets a task that completes once a running write of this queue ended, the completion of its pass included.
    /// </summary>
    /// <returns>A task that completes once the running write ended, completed already if there is none.</returns>
    internal Task WaitForWriteAsync() => Loop.WaitForWriteAsync(this);

    /// <summary>
    /// Gets a task that completes once everything committed so far was written.
    /// </summary>
    /// <returns>A task that completes once the changes were written, completed already if there are none.</returns>
    internal Task WaitForPendingWritesAsync() => Loop.WaitForPendingWritesAsync(this);

    /// <summary>
    /// Writes this queue again, starting with a fresh count of failed writes.
    /// </summary>
    internal void Resume()
    {
        Loop.ResetFailures(this);
        IsPaused = false;
        Signal();
    }

    /// <summary>
    /// Tells the queue that the device got a new transport.
    /// </summary>
    /// <remarks>
    /// <see cref="OnRebind"/> is called before the next write, the batch is a flush. Before the first commit nothing is sent.
    /// </remarks>
    internal void Rebind()
    {
        Volatile.Write(ref _isRebindPending, 1);
        Signal();
    }

    /// <summary>
    /// Calls <see cref="OnRebind"/> and requests a flush if the device got a new transport.
    /// </summary>
    /// <remarks>
    /// Called by the thread writing the queue, right before it takes the next batch.
    /// </remarks>
    private protected void ApplyRebind()
    {
        if (Interlocked.Exchange(ref _isRebindPending, 0) == 0) return;

        try
        {
            OnRebind();
        }
        catch
        {
            // The new transport is not ready, the next write tries again
            Volatile.Write(ref _isRebindPending, 1);
            throw;
        }

        RequestFlush();
    }

    /// <summary>
    /// Called once after the queue was removed from its loop and is no longer written.
    /// </summary>
    /// <remarks>
    /// Queues release what they hold here.
    /// If a write of the loop was running, it is called after that pass ended, on another thread.
    /// </remarks>
    protected virtual void OnDisposed() { }

    /// <summary>
    /// Removes the queue from its loop and releases its resources.
    /// </summary>
    /// <remarks>
    /// The caller is not blocked by a running write, <see cref="OnDisposed"/> waits for the end of its pass.
    /// Called by the device when it is disposed.
    /// </remarks>
    /// <returns>A task that completes once <see cref="OnDisposed"/> was called.</returns>
    internal async Task DisposeAsync()
    {
        if (Interlocked.Exchange(ref _isDisposed, 1) != 0) return;

        await Loop.UnregisterAsync(this).ConfigureAwait(false);
        OnDisposed();
    }

    #endregion
}

/// <inheritdoc cref="UpdateQueue" />
/// <typeparam name="TKey">The type of the key the device uses to address its LEDs.</typeparam>
public abstract class UpdateQueue<TKey> : UpdateQueue
    where TKey : notnull
{
    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly Vector128<float> _resolution;
    private SlotTable _table = new([], [], []);
    private bool _isFlushPending;
    private bool _isRegistered;
    private bool _isOverTransparent;

    // Until the first commit the device keeps what it shows, flushes and heartbeats send nothing
    private bool _isCommitted;

    /// <inheritdoc />
    internal override bool HasPendingUpdate
    {
        get
        {
            if (IsRebindPending) return true;

            lock (_lock)
                return Bitset.Any(_table.PendingDirty);
        }
    }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="UpdateQueue{TKey}"/> class.
    /// </summary>
    /// <param name="loop">The loop writing this queue.</param>
    /// <param name="colorResolution">The number of steps between 0 and 1 the device can show per channel, from 1 to <see cref="UpdateQueue.MAX_COLOR_RESOLUTION"/>.</param>
    protected UpdateQueue(DeviceUpdateLoop loop, int colorResolution = DEFAULT_COLOR_RESOLUTION)
        : base(loop, colorResolution)
    {
        _resolution = Vector128.Create((float)colorResolution);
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
    /// Sets the LEDs that can be sent.
    /// </summary>
    /// <remarks>
    /// All pending changes are dropped, and so is which LEDs were driven over transparent.
    /// The first call adds the queue to its loop.
    /// </remarks>
    /// <param name="output">The output colors of the device, one per slot. The queue reads the colors to send from it.</param>
    /// <param name="slots">The slots of the LEDs that can be sent in ascending order.</param>
    /// <param name="keys">The keys of the LEDs in the order of <paramref name="slots"/>.</param>
    internal void Configure(Color[] output, ReadOnlySpan<int> slots, ReadOnlySpan<TKey> keys)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (slots.Length != keys.Length) throw new ArgumentException("Slots and keys need to have the same length.", nameof(keys));

        for (int i = 0; i < slots.Length; i++)
        {
            if ((slots[i] < 0) || (slots[i] >= output.Length)) throw new ArgumentOutOfRangeException(nameof(slots), $"The slot {slots[i]} is outside of the device.");
            if ((i > 0) && (slots[i] <= slots[i - 1])) throw new ArgumentException("Slots need to be in ascending order without duplicates.", nameof(slots));
        }

        SlotTable table = new(output, slots, keys);
        lock (_lock)
        {
            _table = table;
            _isFlushPending = false;

            if (_isRegistered) return;
            _isRegistered = true;
        }

        Loop.Register(this);
    }

    /// <inheritdoc />
    internal override int Commit(ReadOnlySpan<Color> colors, Color[] output, bool flush, bool overBlack = true)
    {
        lock (_lock)
        {
            _isOverTransparent = !overBlack;
            SlotTable table = _table;

            // A frame that raced a reconfiguration, the next one sends everything anyway
            if ((table.Output != output) || (colors.Length != output.Length)) return 0;

            _isCommitted = true;

            ReadOnlySpan<Vector128<float>> next = MemoryMarshal.Cast<Color, Vector128<float>>(colors);
            Span<Vector128<float>> last = MemoryMarshal.Cast<Color, Vector128<float>>(output.AsSpan());
            int count = overBlack ? CommitOverBlack(table, next, last) : CommitOverTransparent(table, next, last);

            if (flush)
                MarkAllDirty(table);

            return count;
        }
    }

    private int CommitOverBlack(SlotTable table, ReadOnlySpan<Vector128<float>> next, Span<Vector128<float>> last)
    {
        Vector128<float> resolution = _resolution;

        int count = 0;
        int slot = 0;
        if (Vector256.IsHardwareAccelerated)
            count += Commit256(table, next, last, ColorResolution, ref slot);

        for (; slot < next.Length; slot++)
        {
            Vector128<float> requested = next[slot];

            // Alpha is the first component, negative or NaN counts as 0
            float alpha = requested.ToScalar();
            alpha = alpha > 0 ? alpha : 0;

            // Over black, an alpha of 1 survives the rounding exactly
            // Dividing keeps 1 at exactly 1, so multiplying and rounding gives the exact steps back
            Vector128<float> color = Vector128.Round((requested * alpha).WithElement(0, 1.0f) * resolution) / resolution;

            // NaN becomes 0, it would never equal the last output and be sent every frame
            color &= Vector128.Equals(color, color);
            if (Vector128.EqualsAll(color, last[slot])) continue;

            last[slot] = color;
            count++;
            MarkDirty(table, slot);
        }

        return count;
    }

    private int CommitOverTransparent(SlotTable table, ReadOnlySpan<Vector128<float>> next, Span<Vector128<float>> last)
    {
        Vector128<float> resolution = _resolution;
        int[] entries = table.Entries;
        ulong[] driven = table.Driven;

        int count = 0;
        for (int slot = 0; slot < next.Length; slot++)
        {
            Vector128<float> requested = next[slot];

            // Transparent, negative or NaN alpha leaves the LED alone
            if (!(requested.ToScalar() > 0)) continue;

            Vector128<float> color = Vector128.Round(requested.WithElement(0, 1.0f) * resolution) / resolution;
            color &= Vector128.Equals(color, color); // NaN becomes 0

            // The first time it is driven it is sent even if the output did not change, the device never got it
            int entry = entries[slot];
            bool isFirstDrive = (entry >= 0) && !Bitset.IsSet(driven, entry);
            if (!isFirstDrive && Vector128.EqualsAll(color, last[slot])) continue;

            last[slot] = color;
            count++;
            if (entry >= 0)
            {
                Bitset.Set(driven, entry);
                Bitset.Set(table.PendingDirty, entry);
            }
        }

        return count;
    }

    // Two colors at once, same math as Commit
    // Vector512 is not faster here, the memory accesses are the limit
    private static int Commit256(SlotTable table, ReadOnlySpan<Vector128<float>> next, Span<Vector128<float>> last, float resolution, ref int slot)
    {
        ref float nextData = ref Unsafe.As<Vector128<float>, float>(ref MemoryMarshal.GetReference(next));
        ref Vector128<float> lastColors = ref MemoryMarshal.GetReference(last);
        ref float lastData = ref Unsafe.As<Vector128<float>, float>(ref lastColors);
        int[] entries = table.Entries;
        ulong[] pendingDirty = table.PendingDirty;
        Vector256<float> resolutions = Vector256.Create(resolution);

        // Local counter, the ref one would go through memory every step
        int i = slot;
        int count = 0;
        for (; i <= (next.Length - 2); i += 2)
        {
            Vector256<float> requested = Vector256.LoadUnsafe(ref nextData, (nuint)i * 4);
            Vector256<float> alpha = Vector256.Shuffle(requested, Vector256.Create(0, 0, 0, 0, 4, 4, 4, 4));
            alpha &= Vector256.GreaterThan(alpha, Vector256<float>.Zero); // Negative or NaN counts as 0
            Vector256<float> color = Vector256.Round(Vector256.ConditionalSelect(Vector256.Create(-1, 0, 0, 0, -1, 0, 0, 0).AsSingle(),
                                                                                 Vector256<float>.One, requested * alpha) * resolutions) / resolutions;
            color &= Vector256.Equals(color, color); // NaN becomes 0

            // 4 bits per color, a color changed if any of its components did
            uint changed = (~Vector256.Equals(color, Vector256.LoadUnsafe(ref lastData, (nuint)i * 4))).ExtractMostSignificantBits();
            if (changed == 0) continue;

            // Single colors are written from the register, a wider store often crosses a cache line
            if ((changed & 0x0F) != 0) count += Write(ref lastColors, entries, pendingDirty, i, color.GetLower());
            if ((changed & 0xF0) != 0) count += Write(ref lastColors, entries, pendingDirty, i + 1, color.GetUpper());
        }

        slot = i;
        return count;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Write(ref Vector128<float> lastColors, int[] entries, ulong[] pendingDirty, int slot, Vector128<float> color)
    {
        Unsafe.Add(ref lastColors, slot) = color;

        int entry = entries[slot];
        if (entry >= 0)
            Bitset.Set(pendingDirty, entry);

        return 1;
    }

    private static void MarkDirty(SlotTable table, int slot)
    {
        int entry = table.Entries[slot];
        if (entry >= 0)
            Bitset.Set(table.PendingDirty, entry);
    }

    /// <inheritdoc />
    internal override long GetPendingTake()
    {
        lock (_lock)
            return Bitset.Any(_table.PendingDirty) ? TakeCount + 1 : TakeCount;
    }

    /// <inheritdoc />
    internal override void RequestFlush()
    {
        lock (_lock)
            MarkAllDirty(_table);
    }

    /// <summary>
    /// Sends the latest colors of all LEDs again with the next write, without waiting for the next frame.
    /// </summary>
    /// <remarks>
    /// For queues whose transport is ready only later, for example once the SDK handed the device over. A paused queue sends them once it is resumed.
    /// </remarks>
    protected void RequestResend()
    {
        RequestFlush();
        Signal();
    }

    /// <inheritdoc />
    internal override UpdateResult? Process(bool isHeartbeat)
    {
        ApplyRebind();

        SlotTable table;
        bool isFlush;
        lock (_lock)
        {
            table = _table;
            if (!Bitset.Any(table.PendingDirty) && (!isHeartbeat || !_isCommitted)) return null;

            isFlush = _isFlushPending;
            _isFlushPending = false;
            CountTake();

            CopyPendingColors(table);

            (table.PendingDirty, table.WritingDirty) = (table.WritingDirty, table.PendingDirty);
        }

        int count = CollectChanged(table);

        bool isMeasured = RGBNetMetrics.WRITE_DURATION.Enabled;
        long start = isMeasured ? Loop.TimeProvider.GetTimestamp() : 0;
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
        finally
        {
            if (isMeasured)
                RGBNetMetrics.RecordWrite(this, Loop.TimeProvider.GetElapsedTime(start));

            RGBNetMetrics.CountWrite(this, count);
        }

        if (result == UpdateResult.Ok)
            table.WritingDirty.AsSpan().Clear();
        else
            Restore(table, isFlush);

        return result;
    }

    // A full word is 64 entries in a row, mostly the case if everything changed
    private static void CopyPendingColors(SlotTable table)
    {
        ReadOnlySpan<ulong> pending = table.PendingDirty;
        ReadOnlySpan<int> slots = table.Slots;
        ReadOnlySpan<Color> output = table.Output;
        Span<Color> colors = table.Colors;

        for (int word = 0; word < pending.Length; word++)
        {
            ulong bits = pending[word];
            if (bits == 0) continue;

            int start = word << 6;
            if (bits == ulong.MaxValue)
            {
                if (table.IsIdentity)
                    output.Slice(start, 64).CopyTo(colors.Slice(start, 64));
                else
                {
                    ReadOnlySpan<int> wordSlots = slots.Slice(start, 64);
                    Span<Color> wordColors = colors.Slice(start, 64);
                    for (int i = 0; i < wordColors.Length; i++)
                        wordColors[i] = output[wordSlots[i]];
                }

                continue;
            }

            do
            {
                int entry = start + BitOperations.TrailingZeroCount(bits);
                colors[entry] = output[slots[entry]];
                bits &= bits - 1;
            } while (bits != 0);
        }
    }

    private static int CollectChanged(SlotTable table)
    {
        ReadOnlySpan<ulong> writing = table.WritingDirty;
        ReadOnlySpan<int> slots = table.Slots;
        ReadOnlySpan<TKey> keys = table.Keys;
        ReadOnlySpan<Color> colors = table.Colors;
        Span<LedUpdate<TKey>> changed = table.Changed;

        int count = 0;
        for (int word = 0; word < writing.Length; word++)
        {
            ulong bits = writing[word];
            if (bits == 0) continue;

            int start = word << 6;
            if (bits == ulong.MaxValue)
            {
                ReadOnlySpan<int> wordSlots = slots.Slice(start, 64);
                ReadOnlySpan<TKey> wordKeys = keys.Slice(start, 64);
                ReadOnlySpan<Color> wordColors = colors.Slice(start, 64);
                Span<LedUpdate<TKey>> wordChanged = changed.Slice(count, 64);
                for (int i = 0; i < wordChanged.Length; i++)
                    wordChanged[i] = new LedUpdate<TKey>(wordSlots[i], wordKeys[i], wordColors[i]);

                count += 64;
                continue;
            }

            do
            {
                int entry = start + BitOperations.TrailingZeroCount(bits);
                changed[count++] = new LedUpdate<TKey>(slots[entry], keys[entry], colors[entry]);
                bits &= bits - 1;
            } while (bits != 0);
        }

        return count;
    }

    private void Restore(SlotTable table, bool isFlush)
    {
        lock (_lock)
        {
            if (table == _table)
            {
                Bitset.Or(table.PendingDirty, table.WritingDirty);
                _isFlushPending |= isFlush;
            }

            table.WritingDirty.AsSpan().Clear();
        }
    }

    private void MarkAllDirty(SlotTable table)
    {
        // Nothing drove the LEDs yet, sending the output would turn them off
        if (!_isCommitted) return;

        // Over transparent, LEDs nothing drove are left to the device
        if (_isOverTransparent)
            Bitset.Or(table.PendingDirty, table.Driven);
        else
            Bitset.SetAll(table.PendingDirty, table.Slots.Length);

        _isFlushPending = true;
    }

    #endregion

    private sealed class SlotTable
    {
        #region Properties & Fields

        public readonly Color[] Output;
        public readonly int[] Slots;
        public readonly int[] Entries;
        public readonly TKey[] Keys;
        public readonly Color[] Colors;
        public readonly LedUpdate<TKey>[] Changed;

        public readonly bool IsIdentity;

        public ulong[] PendingDirty;
        public ulong[] WritingDirty;

        // The entries a commit over transparent ever drove, a new table starts without
        public readonly ulong[] Driven;

        #endregion

        #region Constructors

        public SlotTable(Color[] output, ReadOnlySpan<int> slots, ReadOnlySpan<TKey> keys)
        {
            this.Output = output;
            this.Slots = [.. slots];
            this.Keys = [.. keys];
            this.Entries = new int[output.Length];
            this.Colors = new Color[slots.Length];
            this.Changed = new LedUpdate<TKey>[slots.Length];
            this.PendingDirty = new ulong[Bitset.GetWordCount(slots.Length)];
            this.WritingDirty = new ulong[PendingDirty.Length];
            this.Driven = new ulong[PendingDirty.Length];

            // The slots are ascending without duplicates, so the last one tells whether they are 0..n-1
            this.IsIdentity = (Slots.Length == 0) || (Slots[^1] == (Slots.Length - 1));

            // A heartbeat sends the output a LED started with until the LED is sent
            Entries.AsSpan().Fill(-1);
            for (int entry = 0; entry < Slots.Length; entry++)
            {
                Entries[Slots[entry]] = entry;
                Colors[entry] = output[Slots[entry]];
            }
        }

        #endregion
    }
}
