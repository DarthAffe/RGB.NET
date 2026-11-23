using System;
using System.Collections.Generic;
using System.Linq;
using HPPH;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Provider;

namespace RGB.NET.Core.Tests.Provider;

[TestClass]
public class UpdateQueueTest
{
    #region Test Types

    private sealed record RecordedBatch((int Slot, string Key, ColorBGRA Color)[] Changed, string[] Keys, ColorBGRA[] Colors, bool IsFlush, bool IsHeartbeat);

    private sealed class TestQueue : UpdateQueue<string>
    {
        public List<RecordedBatch> Batches { get; } = [];
        public Queue<UpdateResult> Results { get; } = new();
        public Exception NextException { get; set; }
        public Action DuringUpdate { get; set; }
        public int RebindCount { get; private set; }

        public TestQueue()
            : base(new DeviceUpdateLoop("Test"))
        { }

        protected override UpdateResult Update(in UpdateBatch<string> batch)
        {
            Batches.Add(new RecordedBatch([.. batch.Changed.ToArray().Select(x => (x.Slot, x.Key, x.Color))],
                                          batch.Keys.ToArray(), batch.Colors.ToArray(), batch.IsFlush, batch.IsHeartbeat));

            DuringUpdate?.Invoke();

            if (NextException != null)
            {
                Exception exception = NextException;
                NextException = null;
                throw exception;
            }

            return Results.TryDequeue(out UpdateResult result) ? result : UpdateResult.Ok;
        }

        protected override void OnRebind() => RebindCount++;
    }

    #endregion

    #region Helper

    private static readonly ColorBGRA RED = new(0, 0, 255, 255);
    private static readonly ColorBGRA GREEN = new(0, 255, 0, 255);
    private static readonly ColorBGRA BLUE = new(255, 0, 0, 255);

    private static TestQueue CreateQueue(int slotCount = 4)
    {
        TestQueue queue = new();
        int[] slots = [.. Enumerable.Range(0, slotCount)];
        queue.Configure(slotCount, slots, [.. slots.Select(x => $"K{x}")]);
        return queue;
    }

    private static void Stage(TestQueue queue, int slotCount, params (int slot, ColorBGRA color)[] changes)
    {
        ColorBGRA[] colors = new ColorBGRA[slotCount];
        ulong[] changed = new ulong[Bitset.GetWordCount(slotCount)];
        foreach ((int slot, ColorBGRA color) in changes)
        {
            colors[slot] = color;
            Bitset.Set(changed, slot);
        }

        queue.Stage(colors, changed);
    }

    #endregion

    #region Tests

    [TestMethod]
    public void NothingIsWrittenWithoutChanges()
    {
        TestQueue queue = CreateQueue();

        Assert.IsFalse(queue.HasPendingUpdate);
        Assert.AreEqual(UpdateResult.Ok, queue.Process(false));
        Assert.IsEmpty(queue.Batches);
    }

    [TestMethod]
    public void ChangedSlotsAreWrittenInSlotOrder()
    {
        TestQueue queue = CreateQueue();

        Stage(queue, 4, (3, RED), (1, GREEN));
        Assert.IsTrue(queue.HasPendingUpdate);
        queue.Process(false);

        RecordedBatch batch = queue.Batches.Single();
        CollectionAssert.AreEqual(new[] { (1, "K1", GREEN), (3, "K3", RED) }, batch.Changed);
        Assert.IsFalse(batch.IsFlush);
        Assert.IsFalse(batch.IsHeartbeat);
        Assert.IsFalse(queue.HasPendingUpdate);
    }

    [TestMethod]
    public void NewestValuePerSlotWins()
    {
        TestQueue queue = CreateQueue();

        Stage(queue, 4, (1, RED), (2, RED));
        Stage(queue, 4, (1, BLUE));
        queue.Process(false);

        CollectionAssert.AreEqual(new[] { (1, "K1", BLUE), (2, "K2", RED) }, queue.Batches.Single().Changed);
    }

    [TestMethod]
    public void ColorsHoldTheLatestValuesOfAllSlots()
    {
        TestQueue queue = CreateQueue();

        Stage(queue, 4, (0, RED));
        queue.Process(false);
        Stage(queue, 4, (2, GREEN));
        queue.Process(false);

        RecordedBatch batch = queue.Batches[1];
        CollectionAssert.AreEqual(new[] { "K0", "K1", "K2", "K3" }, batch.Keys);
        CollectionAssert.AreEqual(new[] { RED, default, GREEN, default }, batch.Colors);
        Assert.HasCount(1, batch.Changed);
    }

    [TestMethod]
    public void StageAllIsWrittenAsFlush()
    {
        TestQueue queue = CreateQueue();

        queue.StageAll([RED, GREEN, BLUE, RED]);
        queue.Process(false);

        RecordedBatch batch = queue.Batches.Single();
        Assert.IsTrue(batch.IsFlush);
        CollectionAssert.AreEqual(new[] { (0, "K0", RED), (1, "K1", GREEN), (2, "K2", BLUE), (3, "K3", RED) }, batch.Changed);
    }

    [TestMethod]
    public void FlushIsMergedWithLaterChanges()
    {
        TestQueue queue = CreateQueue();

        queue.StageAll([RED, RED, RED, RED]);
        Stage(queue, 4, (2, BLUE));
        queue.Process(false);

        RecordedBatch batch = queue.Batches.Single();
        Assert.IsTrue(batch.IsFlush);
        Assert.HasCount(4, batch.Changed);
        Assert.AreEqual(BLUE, batch.Changed[2].Color);
    }

    [TestMethod]
    public void RequestFlushResendsTheLatestValues()
    {
        TestQueue queue = CreateQueue();

        Stage(queue, 4, (1, GREEN));
        queue.Process(false);
        queue.RequestFlush();
        queue.Process(false);

        RecordedBatch batch = queue.Batches[1];
        Assert.IsTrue(batch.IsFlush);
        CollectionAssert.AreEqual(new[] { (0, "K0", default(ColorBGRA)), (1, "K1", GREEN), (2, "K2", default(ColorBGRA)), (3, "K3", default(ColorBGRA)) }, batch.Changed);

        queue.Process(false);
        Assert.HasCount(2, queue.Batches);
    }

    [TestMethod]
    public void HeartbeatIsWrittenWithoutChanges()
    {
        TestQueue queue = CreateQueue();

        queue.Process(true);

        RecordedBatch batch = queue.Batches.Single();
        Assert.IsTrue(batch.IsHeartbeat);
        Assert.IsEmpty(batch.Changed);
        Assert.HasCount(4, batch.Keys);
    }

    [TestMethod]
    [DataRow(UpdateResult.Retry)]
    [DataRow(UpdateResult.DeviceGone)]
    [DataRow(UpdateResult.SessionLost)]
    public void FailedWritesKeepTheChanges(UpdateResult failure)
    {
        TestQueue queue = CreateQueue();
        queue.Results.Enqueue(failure);

        Stage(queue, 4, (1, RED));
        Assert.AreEqual(failure, queue.Process(false));
        Assert.IsTrue(queue.HasPendingUpdate);

        Stage(queue, 4, (2, GREEN));
        Assert.AreEqual(UpdateResult.Ok, queue.Process(false));

        CollectionAssert.AreEqual(new[] { (1, "K1", RED), (2, "K2", GREEN) }, queue.Batches[1].Changed);
        Assert.IsFalse(queue.HasPendingUpdate);
    }

    [TestMethod]
    public void RetriedSlotsAreWrittenWithTheNewestValue()
    {
        TestQueue queue = CreateQueue();
        queue.Results.Enqueue(UpdateResult.Retry);

        Stage(queue, 4, (1, RED));
        queue.Process(false);
        Stage(queue, 4, (1, BLUE));
        queue.Process(false);

        CollectionAssert.AreEqual(new[] { (1, "K1", BLUE) }, queue.Batches[1].Changed);
    }

    [TestMethod]
    public void FailedFlushIsRetriedAsFlush()
    {
        TestQueue queue = CreateQueue();
        queue.Results.Enqueue(UpdateResult.Retry);

        queue.StageAll([RED, RED, RED, RED]);
        queue.Process(false);
        queue.Process(false);

        Assert.IsTrue(queue.Batches[1].IsFlush);
        Assert.HasCount(4, queue.Batches[1].Changed);
    }

    [TestMethod]
    public void ExceptionsKeepTheChanges()
    {
        TestQueue queue = CreateQueue();
        queue.NextException = new InvalidOperationException();

        Stage(queue, 4, (1, RED));
        Assert.ThrowsExactly<InvalidOperationException>(() => queue.Process(false));
        Assert.IsTrue(queue.HasPendingUpdate);

        queue.Process(false);
        CollectionAssert.AreEqual(new[] { (1, "K1", RED) }, queue.Batches[1].Changed);
    }

    [TestMethod]
    public void ChangesStagedDuringAWriteAreWrittenNext()
    {
        TestQueue queue = CreateQueue();
        queue.DuringUpdate = () =>
        {
            queue.DuringUpdate = null;
            Stage(queue, 4, (3, GREEN));
        };

        Stage(queue, 4, (0, RED));
        queue.Process(false);
        queue.Process(false);

        CollectionAssert.AreEqual(new[] { (0, "K0", RED) }, queue.Batches[0].Changed);
        CollectionAssert.AreEqual(new[] { (3, "K3", GREEN) }, queue.Batches[1].Changed);
    }

    [TestMethod]
    public void RebindCallsOnRebindAndFlushes()
    {
        TestQueue queue = CreateQueue();

        Stage(queue, 4, (2, BLUE));
        queue.Process(false);
        queue.Rebind();
        queue.Process(false);

        Assert.AreEqual(1, queue.RebindCount);
        Assert.IsTrue(queue.Batches[1].IsFlush);
        Assert.AreEqual(BLUE, queue.Batches[1].Changed[2].Color);
    }

    [TestMethod]
    public void SlotsWithoutKeyAreNeverWritten()
    {
        TestQueue queue = new();
        queue.Configure(5, [1, 3], ["A", "B"]);

        Stage(queue, 5, (0, RED), (1, RED), (2, RED), (3, GREEN), (4, RED));
        queue.Process(false);

        RecordedBatch batch = queue.Batches.Single();
        CollectionAssert.AreEqual(new[] { (1, "A", RED), (3, "B", GREEN) }, batch.Changed);
        CollectionAssert.AreEqual(new[] { "A", "B" }, batch.Keys);
    }

    [TestMethod]
    public void QueueWorksAcrossBitsetWords()
    {
        TestQueue queue = CreateQueue(200);

        Stage(queue, 200, (0, RED), (63, RED), (64, GREEN), (199, BLUE));
        queue.Process(false);

        CollectionAssert.AreEqual(new[] { 0, 63, 64, 199 }, queue.Batches.Single().Changed.Select(x => x.Slot).ToArray());

        queue.StageAll(new ColorBGRA[200]);
        queue.Process(false);
        Assert.HasCount(200, queue.Batches[1].Changed);
    }

    [TestMethod]
    public void ConfigureDropsStagedChanges()
    {
        TestQueue queue = CreateQueue();

        Stage(queue, 4, (1, RED));
        queue.RequestFlush();
        queue.Configure(2, [0, 1], ["X", "Y"]);

        Assert.IsFalse(queue.HasPendingUpdate);
        Assert.AreEqual(UpdateResult.Ok, queue.Process(false));
        Assert.IsEmpty(queue.Batches);
    }

    [TestMethod]
    public void StaleFramesAreIgnoredAfterConfigure()
    {
        TestQueue queue = CreateQueue();
        queue.Configure(2, [0, 1], ["X", "Y"]);

        Stage(queue, 4, (1, RED));

        Assert.IsFalse(queue.HasPendingUpdate);
    }

    [TestMethod]
    public void FailedWriteIsNotRestoredAfterConfigure()
    {
        TestQueue queue = CreateQueue();
        queue.Results.Enqueue(UpdateResult.Retry);
        queue.DuringUpdate = () => queue.Configure(2, [0, 1], ["X", "Y"]);

        Stage(queue, 4, (3, RED));
        queue.Process(false);

        Assert.IsFalse(queue.HasPendingUpdate);
    }

    [TestMethod]
    public void ConfigureValidatesSlots()
    {
        TestQueue queue = new();

        Assert.ThrowsExactly<ArgumentException>(() => queue.Configure(4, [0, 1], ["A"]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => queue.Configure(4, [4], ["A"]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => queue.Configure(4, [-1], ["A"]));
        Assert.ThrowsExactly<ArgumentException>(() => queue.Configure(4, [2, 1], ["A", "B"]));
        Assert.ThrowsExactly<ArgumentException>(() => queue.Configure(4, [1, 1], ["A", "B"]));
    }

    [TestMethod]
    public void BatchRequiresMatchingKeysAndColors()
        => Assert.ThrowsExactly<ArgumentException>(() => { _ = new UpdateBatch<string>([], ["A"], [], false, false); });

    #endregion
}
