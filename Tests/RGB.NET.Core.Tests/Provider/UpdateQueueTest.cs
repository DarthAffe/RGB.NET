using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Provider;

namespace RGB.NET.Core.Tests.Provider;

[TestClass]
public class UpdateQueueTest
{
    #region Test Types

    private sealed record RecordedBatch((int Slot, string Key, Core.Color Color)[] Changed, string[] Keys, Core.Color[] Colors, bool IsFlush, bool IsHeartbeat);

    private sealed class TestQueue : UpdateQueue<string>
    {
        public List<RecordedBatch> Batches { get; } = [];
        public Queue<UpdateResult> Results { get; } = new();
        public Exception NextException { get; set; }
        public Action DuringUpdate { get; set; }
        public int RebindCount { get; private set; }
        public Core.Color[] Output { get; private set; }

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

        public void Configure(int slotCount, int[] slots, string[] keys)
        {
            // Black like the output of a device
            Output = new Core.Color[slotCount];
            Array.Fill(Output, BLACK);
            Configure(Output, slots, keys);
        }
    }

    #endregion

    #region Helper

    private static readonly Core.Color RED = new(1f, 1, 0, 0);
    private static readonly Core.Color GREEN = new(1f, 0, 1, 0);
    private static readonly Core.Color BLUE = new(1f, 0, 0, 1);
    private static readonly Core.Color BLACK = new(1f, 0, 0, 0);

    private static TestQueue CreateQueue(int slotCount = 4)
    {
        TestQueue queue = new();
        int[] slots = [.. Enumerable.Range(0, slotCount)];
        queue.Configure(slotCount, slots, [.. slots.Select(x => $"K{x}")]);
        return queue;
    }

    private static int Commit(TestQueue queue, params (int slot, Core.Color color)[] changes)
    {
        Core.Color[] colors = [.. queue.Output];
        foreach ((int slot, Core.Color color) in changes)
            colors[slot] = color;

        return queue.Commit(colors, queue.Output, false);
    }

    private static void CommitAll(TestQueue queue, Core.Color[] colors) => queue.Commit(colors, queue.Output, true);

    // Everything else is transparent and not driven
    private static int CommitOverTransparent(TestQueue queue, bool flush, params (int slot, Core.Color color)[] changes)
    {
        Core.Color[] colors = new Core.Color[queue.Output.Length];
        foreach ((int slot, Core.Color color) in changes)
            colors[slot] = color;

        return queue.Commit(colors, queue.Output, flush, false);
    }

    // Mostly normal colors, with alphas of 0, NaN and components outside of 0..1
    private static Core.Color CreateEdgeCaseColor(Random random)
    {
        float alpha = random.Next(8) switch
        {
            0 => 0,
            1 => 0.001f,
            2 => float.NaN,
            3 => 1,
            _ => random.NextSingle()
        };

        float Component() => random.Next(10) switch
        {
            0 => float.NaN,
            1 => -0.5f,
            2 => 1.5f,
            _ => random.NextSingle()
        };

        // Not clamped, a renderer can write anything into the requested colors
        return Unsafe.BitCast<Vector128<float>, Core.Color>(Vector128.Create(alpha, Component(), Component(), Component()));
    }

    // Opaque and exact in 8 bit to survive the rounding in Commit
    private static Core.Color[] CreateDistinctColors(int count) => [.. Enumerable.Range(0, count).Select(x => Core.Color.FromRgb((byte)x, (byte)(255 - x), (byte)(x * 7)))];

    #endregion

    #region Tests

    [TestMethod]
    public void QueueBaseCantBeDerivedOutsideOfCore()
    {
        ConstructorInfo[] constructors = typeof(UpdateQueue).GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        Assert.IsNotEmpty(constructors);
        Assert.IsTrue(constructors.All(x => x.IsFamilyAndAssembly));
    }

    [TestMethod]
    public void NothingIsWrittenWithoutChanges()
    {
        TestQueue queue = CreateQueue();

        Assert.IsFalse(queue.HasPendingUpdate);
        Assert.IsNull(queue.Process(false));
        Assert.IsEmpty(queue.Batches);
    }

    [TestMethod]
    public void ChangedSlotsAreWrittenInSlotOrder()
    {
        TestQueue queue = CreateQueue();

        Commit(queue, (3, RED), (1, GREEN));
        Assert.IsTrue(queue.HasPendingUpdate);
        queue.Process(false);

        RecordedBatch batch = queue.Batches.Single();
        CollectionAssert.AreEqual(new[] { (1, "K1", GREEN), (3, "K3", RED) }, batch.Changed);
        Assert.IsFalse(batch.IsFlush);
        Assert.IsFalse(batch.IsHeartbeat);
        Assert.IsFalse(queue.HasPendingUpdate);
    }

    [TestMethod]
    public void OnlyChangedColorsAreMarked()
    {
        TestQueue queue = CreateQueue();

        Assert.AreEqual(2, Commit(queue, (0, RED), (2, GREEN)));
        queue.Process(false);
        Assert.AreEqual(0, Commit(queue, (0, RED), (2, GREEN)));
        Assert.AreEqual(0, Commit(queue, (1, Core.Color.Transparent)));

        Assert.IsFalse(queue.HasPendingUpdate);
        CollectionAssert.AreEqual(new[] { RED, BLACK, GREEN, BLACK }, queue.Output);
    }

    [TestMethod]
    public void TranslucentColorsAreCompositedOverBlack()
    {
        TestQueue queue = CreateQueue();

        Assert.AreEqual(3, Commit(queue, (0, new Core.Color(0.5f, 1, 0.5f, 0)), (1, new Core.Color(0.2f, 1, 1, 1)), (2, RED)));
        queue.Process(false);

        Core.Color[] expected = [Core.Color.FromRgb(128, 64, 0), Core.Color.FromRgb(51, 51, 51), RED];
        CollectionAssert.AreEqual(expected, queue.Output[..3]);
        CollectionAssert.AreEqual(expected, queue.Batches.Single().Changed.Select(x => x.Color).ToArray());
        Assert.IsTrue(queue.Output[..3].All(x => x.A == 1));

        // The same color at another alpha is a different output
        Assert.AreEqual(1, Commit(queue, (2, new Core.Color(0.5f, 1, 0, 0))));
        Assert.AreEqual(Core.Color.FromRgb(128, 0, 0), queue.Output[2]);
    }

    [TestMethod]
    public void TransparentColorsTurnTheLedsOff()
    {
        TestQueue queue = CreateQueue();
        Commit(queue, (0, RED), (1, RED), (2, RED), (3, RED));
        queue.Process(false);

        Core.Color negative = Core.Color.FromVector128Unclamped(Vector128.Create(-1f, 0, 1, 0));
        Core.Color nan = Core.Color.FromVector128Unclamped(Vector128.Create(float.NaN, 0, 1, 0));
        Assert.AreEqual(4, Commit(queue, (0, new Core.Color(0f, 0, 1, 0)), (1, new Core.Color(0.001f, 0, 1, 0)), (2, negative), (3, nan)));

        queue.Process(false);
        CollectionAssert.AreEqual(new[] { BLACK, BLACK, BLACK, BLACK }, queue.Output);
        CollectionAssert.AreEqual(new[] { (0, "K0", BLACK), (1, "K1", BLACK), (2, "K2", BLACK), (3, "K3", BLACK) }, queue.Batches[1].Changed);

        // Still off, nothing to send
        Assert.AreEqual(0, Commit(queue, (0, Core.Color.Transparent), (3, nan)));
        Assert.IsFalse(queue.HasPendingUpdate);

        // The smallest step is sent
        Assert.AreEqual(1, Commit(queue, (1, new Core.Color(0.003f, 1, 1, 0))));
        Assert.AreEqual(Core.Color.FromRgb(1, 1, 0), queue.Output[1]);
    }

    [TestMethod]
    public void NaNComponentsAreSentAsZeroOnlyOnce()
    {
        TestQueue queue = CreateQueue(5);
        Core.Color[] colors =
        [
            Core.Color.FromVector128Unclamped(Vector128.Create(1, float.NaN, 1, 0)),
            Core.Color.FromVector128Unclamped(Vector128.Create(0.5f, 1, float.NaN, 0)),
            Core.Color.FromVector128Unclamped(Vector128.Create(0, float.PositiveInfinity, 0, 0)),
            Core.Color.FromVector128Unclamped(Vector128.Create(float.NaN, float.NaN, float.NaN, float.NaN)),
            RED
        ];

        Assert.AreEqual(3, queue.Commit(colors, queue.Output, false));
        CollectionAssert.AreEqual(new[] { GREEN, Core.Color.FromRgb(128, 0, 0), BLACK, BLACK, RED }, queue.Output);

        // Without NaN in the output the diff finds nothing new
        Assert.AreEqual(0, queue.Commit(colors, queue.Output, false));
    }

    [TestMethod]
    public void OverTransparentTranslucentColorsAreSentUnscaled()
    {
        TestQueue queue = CreateQueue();

        Assert.AreEqual(2, CommitOverTransparent(queue, false, (0, new Core.Color(0.5f, 1, 0.5f, 0)), (1, new Core.Color(0.001f, 0, 0, 1))));
        queue.Process(false);

        CollectionAssert.AreEqual(new[] { (0, "K0", Core.Color.FromRgb(255, 128, 0)), (1, "K1", BLUE) }, queue.Batches.Single().Changed);
        CollectionAssert.AreEqual(new[] { Core.Color.FromRgb(255, 128, 0), BLUE, BLACK, BLACK }, queue.Output);
    }

    [TestMethod]
    public void OverTransparentTransparentColorsKeepTheOutputAndSendNothing()
    {
        TestQueue queue = CreateQueue();
        CommitOverTransparent(queue, false, (0, RED));
        queue.Process(false);

        Core.Color negative = Core.Color.FromVector128Unclamped(Vector128.Create(-1f, 0, 1, 0));
        Core.Color nan = Core.Color.FromVector128Unclamped(Vector128.Create(float.NaN, 0, 1, 0));
        Assert.AreEqual(0, CommitOverTransparent(queue, false, (0, Core.Color.Transparent), (1, negative), (2, nan)));

        Assert.IsFalse(queue.HasPendingUpdate);
        CollectionAssert.AreEqual(new[] { RED, BLACK, BLACK, BLACK }, queue.Output);
    }

    [TestMethod]
    public void OverTransparentTheFirstDriveIsSentEvenWithoutChange()
    {
        TestQueue queue = CreateQueue();

        // The output starts black, but the device never got it
        Assert.AreEqual(1, CommitOverTransparent(queue, false, (2, BLACK)));
        queue.Process(false);
        CollectionAssert.AreEqual(new[] { (2, "K2", BLACK) }, queue.Batches.Single().Changed);

        Assert.AreEqual(0, CommitOverTransparent(queue, false, (2, BLACK)));
        Assert.IsFalse(queue.HasPendingUpdate);
    }

    [TestMethod]
    public void OverTransparentFlushesOnlySendDrivenLeds()
    {
        TestQueue queue = CreateQueue();

        // Nothing driven, nothing to flush
        CommitOverTransparent(queue, true);
        Assert.IsFalse(queue.HasPendingUpdate);

        CommitOverTransparent(queue, false, (1, RED), (3, GREEN));
        queue.Process(false);
        queue.Batches.Clear();

        CommitOverTransparent(queue, true);
        queue.Process(false);
        queue.RequestFlush();
        queue.Process(false);
        queue.Rebind();
        queue.Process(false);

        Assert.HasCount(3, queue.Batches);
        foreach (RecordedBatch batch in queue.Batches)
        {
            Assert.IsTrue(batch.IsFlush);
            CollectionAssert.AreEqual(new[] { (1, "K1", RED), (3, "K3", GREEN) }, batch.Changed);

            // Whole frames still have the undriven LEDs, black until driven
            CollectionAssert.AreEqual(new[] { BLACK, RED, BLACK, GREEN }, batch.Colors);
        }
    }

    [TestMethod]
    public void OverTransparentConfigureForgetsTheDrivenLeds()
    {
        TestQueue queue = CreateQueue();
        CommitOverTransparent(queue, false, (1, RED));
        queue.Process(false);

        queue.Configure(4, [0, 1, 2, 3], ["K0", "K1", "K2", "K3"]);
        CommitOverTransparent(queue, true);
        Assert.IsFalse(queue.HasPendingUpdate);
    }

    [TestMethod]
    public void FlushesFollowTheLastCommit()
    {
        TestQueue queue = CreateQueue();
        CommitOverTransparent(queue, false, (1, RED));
        queue.Process(false);

        Commit(queue);
        queue.RequestFlush();
        queue.Process(false);

        Assert.HasCount(4, queue.Batches[^1].Changed);
    }

    [TestMethod]
    public void NewestValuePerSlotWins()
    {
        TestQueue queue = CreateQueue();

        Commit(queue, (1, RED), (2, RED));
        Commit(queue, (1, BLUE));
        queue.Process(false);

        CollectionAssert.AreEqual(new[] { (1, "K1", BLUE), (2, "K2", RED) }, queue.Batches.Single().Changed);
    }

    [TestMethod]
    public void ColorsHoldTheLatestValuesOfAllSlots()
    {
        TestQueue queue = CreateQueue();

        Commit(queue, (0, RED));
        queue.Process(false);
        Commit(queue, (2, GREEN));
        queue.Process(false);

        RecordedBatch batch = queue.Batches[1];
        CollectionAssert.AreEqual(new[] { "K0", "K1", "K2", "K3" }, batch.Keys);
        CollectionAssert.AreEqual(new[] { RED, BLACK, GREEN, BLACK }, batch.Colors);
        Assert.HasCount(1, batch.Changed);
    }

    [TestMethod]
    public void FlushIsWrittenWithAllLeds()
    {
        TestQueue queue = CreateQueue();

        CommitAll(queue, [RED, GREEN, BLUE, RED]);
        queue.Process(false);

        RecordedBatch batch = queue.Batches.Single();
        Assert.IsTrue(batch.IsFlush);
        CollectionAssert.AreEqual(new[] { (0, "K0", RED), (1, "K1", GREEN), (2, "K2", BLUE), (3, "K3", RED) }, batch.Changed);
    }

    [TestMethod]
    public void FlushIsMergedWithLaterChanges()
    {
        TestQueue queue = CreateQueue();

        CommitAll(queue, [RED, RED, RED, RED]);
        Commit(queue, (2, BLUE));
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

        Commit(queue, (1, GREEN));
        queue.Process(false);
        queue.RequestFlush();
        queue.Process(false);

        RecordedBatch batch = queue.Batches[1];
        Assert.IsTrue(batch.IsFlush);
        CollectionAssert.AreEqual(new[] { (0, "K0", BLACK), (1, "K1", GREEN), (2, "K2", BLACK), (3, "K3", BLACK) }, batch.Changed);

        queue.Process(false);
        Assert.HasCount(2, queue.Batches);
    }

    [TestMethod]
    public void HeartbeatIsWrittenWithoutChanges()
    {
        TestQueue queue = CreateQueue();
        Commit(queue, (1, GREEN));
        queue.Process(false);

        queue.Process(true);

        RecordedBatch batch = queue.Batches[1];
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

        Commit(queue, (1, RED));
        Assert.AreEqual(failure, queue.Process(false));
        Assert.IsTrue(queue.HasPendingUpdate);

        Commit(queue, (2, GREEN));
        Assert.AreEqual(UpdateResult.Ok, queue.Process(false));

        CollectionAssert.AreEqual(new[] { (1, "K1", RED), (2, "K2", GREEN) }, queue.Batches[1].Changed);
        Assert.IsFalse(queue.HasPendingUpdate);
    }

    [TestMethod]
    public void RetriedSlotsAreWrittenWithTheNewestValue()
    {
        TestQueue queue = CreateQueue();
        queue.Results.Enqueue(UpdateResult.Retry);

        Commit(queue, (1, RED));
        queue.Process(false);
        Commit(queue, (1, BLUE));
        queue.Process(false);

        CollectionAssert.AreEqual(new[] { (1, "K1", BLUE) }, queue.Batches[1].Changed);
    }

    [TestMethod]
    public void FailedFlushIsRetriedAsFlush()
    {
        TestQueue queue = CreateQueue();
        queue.Results.Enqueue(UpdateResult.Retry);

        CommitAll(queue, [RED, RED, RED, RED]);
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

        Commit(queue, (1, RED));
        Assert.ThrowsExactly<InvalidOperationException>(() => queue.Process(false));
        Assert.IsTrue(queue.HasPendingUpdate);

        queue.Process(false);
        CollectionAssert.AreEqual(new[] { (1, "K1", RED) }, queue.Batches[1].Changed);
    }

    [TestMethod]
    public void ChangesCommittedDuringAWriteAreWrittenNext()
    {
        TestQueue queue = CreateQueue();
        queue.DuringUpdate = () =>
        {
            queue.DuringUpdate = null;
            Commit(queue, (3, GREEN));
        };

        Commit(queue, (0, RED));
        queue.Process(false);
        queue.Process(false);

        CollectionAssert.AreEqual(new[] { (0, "K0", RED) }, queue.Batches[0].Changed);
        CollectionAssert.AreEqual(new[] { (3, "K3", GREEN) }, queue.Batches[1].Changed);
    }

    [TestMethod]
    public void NothingIsWrittenBeforeTheFirstCommit()
    {
        TestQueue queue = CreateQueue();

        queue.RequestFlush();
        queue.Process(false);
        queue.Rebind();
        queue.Process(false);
        queue.Process(true);

        Assert.AreEqual(1, queue.RebindCount);
        Assert.IsEmpty(queue.Batches);
    }

    [TestMethod]
    public void TheFirstCommitIsWrittenAfterFlushesThatSentNothing()
    {
        TestQueue queue = CreateQueue();
        queue.RequestFlush();
        queue.Process(false);

        CommitAll(queue, [RED, GREEN, BLUE, BLACK]);
        queue.Process(false);

        RecordedBatch batch = queue.Batches.Single();
        Assert.IsTrue(batch.IsFlush);
        CollectionAssert.AreEqual(new[] { (0, "K0", RED), (1, "K1", GREEN), (2, "K2", BLUE), (3, "K3", BLACK) }, batch.Changed);
    }

    [TestMethod]
    public void RebindCallsOnRebindAndFlushes()
    {
        TestQueue queue = CreateQueue();

        Commit(queue, (2, BLUE));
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

        Assert.AreEqual(5, Commit(queue, (0, RED), (1, RED), (2, RED), (3, GREEN), (4, RED)));
        queue.Process(false);

        RecordedBatch batch = queue.Batches.Single();
        CollectionAssert.AreEqual(new[] { (1, "A", RED), (3, "B", GREEN) }, batch.Changed);
        CollectionAssert.AreEqual(new[] { "A", "B" }, batch.Keys);
    }

    [TestMethod]
    public void QueueWorksAcrossBitsetWords()
    {
        TestQueue queue = CreateQueue(200);

        Commit(queue, (0, RED), (63, RED), (64, GREEN), (199, BLUE));
        queue.Process(false);

        CollectionAssert.AreEqual(new[] { 0, 63, 64, 199 }, queue.Batches.Single().Changed.Select(x => x.Slot).ToArray());

        CommitAll(queue, new Core.Color[200]);
        queue.Process(false);
        Assert.HasCount(200, queue.Batches[1].Changed);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(7)]
    [DataRow(9)]
    [DataRow(13)]
    [DataRow(67)]
    public void CommitMatchesTheMathOfSingleColors(int slotCount)
    {
        // Lengths that end in every tail of the 4- and 2-color steps
        TestQueue queue = CreateQueue(slotCount);
        Core.Color[] expectedOutput = [.. queue.Output];
        Random random = new(slotCount);

        Core.Color[] colors = new Core.Color[slotCount];
        for (int frame = 0; frame < 4; frame++)
        {
            for (int i = 0; i < slotCount; i++)
                if ((frame == 0) || (random.Next(3) == 0))
                    colors[i] = CreateEdgeCaseColor(random);

            HashSet<int> expectedChanged = [];
            for (int i = 0; i < slotCount; i++)
            {
                Vector128<float> requested = colors[i].AsVector128();
                float alpha = requested.ToScalar();
                if (!(alpha > 0)) alpha = 0;

                Vector128<float> color = Vector128.Round((requested * alpha).WithElement(0, 1.0f) * 255) / 255;
                color = Vector128.ConditionalSelect(Vector128.Equals(color, color), color, Vector128<float>.Zero);
                if (Vector128.EqualsAll(color, expectedOutput[i].AsVector128())) continue;

                expectedOutput[i] = Unsafe.BitCast<Vector128<float>, Core.Color>(color);
                expectedChanged.Add(i);
            }

            Assert.AreEqual(expectedChanged.Count, queue.Commit(colors, queue.Output, false), $"Frame {frame}");
            CollectionAssert.AreEqual(expectedOutput.Select(x => x.AsVector128()).ToArray(), queue.Output.Select(x => x.AsVector128()).ToArray(), $"Frame {frame}");

            queue.Batches.Clear();
            queue.Process(false);
            CollectionAssert.AreEquivalent(expectedChanged.ToArray(), queue.Batches.SelectMany(x => x.Changed).Select(x => x.Slot).ToArray(), $"Frame {frame}");
        }
    }

    [TestMethod]
    public void FullWordsAreWrittenWithTheirColors()
    {
        TestQueue queue = CreateQueue(200);
        Core.Color[] colors = CreateDistinctColors(200);

        Assert.AreEqual(200, queue.Commit(colors, queue.Output, false));
        queue.Process(false);

        RecordedBatch batch = queue.Batches.Single();
        CollectionAssert.AreEqual(Enumerable.Range(0, 200).Select(x => (x, $"K{x}", colors[x])).ToArray(), batch.Changed);
        CollectionAssert.AreEqual(colors, batch.Colors);
    }

    [TestMethod]
    public void FullWordsWithoutKeysInBetweenAreWrittenWithTheirColors()
    {
        // Slot 5 and 150 have no key, the entries are shifted against the slots
        int[] slots = [.. Enumerable.Range(0, 200).Where(x => (x != 5) && (x != 150))];
        TestQueue queue = new();
        queue.Configure(200, slots, [.. slots.Select(x => $"K{x}")]);
        Core.Color[] colors = CreateDistinctColors(200);

        queue.Commit(colors, queue.Output, false);
        queue.Process(false);

        RecordedBatch batch = queue.Batches.Single();
        CollectionAssert.AreEqual(slots.Select(x => (x, $"K{x}", colors[x])).ToArray(), batch.Changed);
        CollectionAssert.AreEqual(slots.Select(x => colors[x]).ToArray(), batch.Colors);
    }

    [TestMethod]
    public void FullAndPartialWordsAreWrittenTogether()
    {
        TestQueue queue = CreateQueue(200);
        Core.Color[] colors = CreateDistinctColors(200);
        queue.Commit(colors, queue.Output, false);
        queue.Process(false);

        // Entries 64..127 are a full word, 3 and 130 are single bits around it
        int[] changedSlots = [3, .. Enumerable.Range(64, 64), 130];
        Core.Color[] next = [.. colors];
        foreach (int slot in changedSlots)
            next[slot] = RED;

        queue.Commit(next, queue.Output, false);
        queue.Process(false);

        RecordedBatch batch = queue.Batches[1];
        CollectionAssert.AreEqual(changedSlots.Select(x => (x, $"K{x}", RED)).ToArray(), batch.Changed);
        CollectionAssert.AreEqual(next, batch.Colors);
    }

    [TestMethod]
    public void ConfigureDropsPendingChanges()
    {
        TestQueue queue = CreateQueue();

        Commit(queue, (1, RED));
        queue.RequestFlush();
        queue.Configure(2, [0, 1], ["X", "Y"]);

        Assert.IsFalse(queue.HasPendingUpdate);
        Assert.IsNull(queue.Process(false));
        Assert.IsEmpty(queue.Batches);
    }

    [TestMethod]
    public void StaleFramesAreIgnoredAfterConfigure()
    {
        TestQueue queue = CreateQueue();
        Core.Color[] staleOutput = queue.Output;
        queue.Configure(2, [0, 1], ["X", "Y"]);

        Assert.AreEqual(0, queue.Commit([RED, RED, RED, RED], staleOutput, false));

        Assert.IsFalse(queue.HasPendingUpdate);
        Assert.AreEqual(BLACK, staleOutput[0]);
    }

    [TestMethod]
    public void FailedWriteIsNotRestoredAfterConfigure()
    {
        TestQueue queue = CreateQueue();
        queue.Results.Enqueue(UpdateResult.Retry);
        queue.DuringUpdate = () => queue.Configure(2, [0, 1], ["X", "Y"]);

        Commit(queue, (3, RED));
        queue.Process(false);

        Assert.IsFalse(queue.HasPendingUpdate);
    }

    [TestMethod]
    public void ConfigureValidatesSlots()
    {
        TestQueue queue = new();

        Assert.ThrowsExactly<ArgumentException>(() => queue.Configure(new Core.Color[4], [0, 1], ["A"]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => queue.Configure(new Core.Color[4], [4], ["A"]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => queue.Configure(new Core.Color[4], [-1], ["A"]));
        Assert.ThrowsExactly<ArgumentException>(() => queue.Configure(new Core.Color[4], [2, 1], ["A", "B"]));
        Assert.ThrowsExactly<ArgumentException>(() => queue.Configure(new Core.Color[4], [1, 1], ["A", "B"]));
    }

    [TestMethod]
    public void BatchRequiresMatchingKeysAndColors()
        => Assert.ThrowsExactly<ArgumentException>(() => { _ = new UpdateBatch<string>([], ["A"], [], false, false); });

    #endregion
}
