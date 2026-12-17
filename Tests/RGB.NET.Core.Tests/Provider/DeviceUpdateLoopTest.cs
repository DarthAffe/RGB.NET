using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Provider;

namespace RGB.NET.Core.Tests.Provider;

[TestClass]
public class DeviceUpdateLoopTest
{
    #region Constants

    // Only a safety net against hanging tests, nothing waits for it to pass
    private static readonly TimeSpan TEST_TIMEOUT = TimeSpan.FromSeconds(10);

    private const int SLOT_COUNT = 4;

    #endregion

    #region Properties & Fields

    private readonly List<DeviceUpdateLoop> _ownedLoops = [];

    #endregion

    #region Setup

    // The loops are not disposable outside of Core, providers own them
    private DeviceUpdateLoop Own(DeviceUpdateLoop loop)
    {
        _ownedLoops.Add(loop);
        return loop;
    }

    [TestCleanup]
    public void Cleanup()
    {
        foreach (DeviceUpdateLoop loop in _ownedLoops)
            loop.Dispose();
    }

    #endregion

    #region Test Types

    private sealed class LoopQueue : UpdateQueue<int>
    {
        public BlockingCollection<bool> Writes { get; } = new();
        public ConcurrentQueue<UpdateResult> Results { get; } = new();
        public Exception NextException { get; set; }
        public ManualResetEventSlim Gate { get; set; }
        public ManualResetEventSlim Entered { get; } = new();
        public Action DuringUpdate { get; set; }
        public bool IsWriting { get; private set; }
        public int ThreadId { get; private set; }
        public bool WasDisposedWhileWriting { get; private set; }

        private readonly Core.Color[] _output = new Core.Color[SLOT_COUNT];

        public LoopQueue(DeviceUpdateLoop loop)
            : base(loop)
        {
            int[] slots = [.. Enumerable.Range(0, SLOT_COUNT)];
            Configure(_output, slots, slots);
        }

        protected override UpdateResult Update(in UpdateBatch<int> batch)
        {
            IsWriting = true;
            ThreadId = Environment.CurrentManagedThreadId;
            try
            {
                Entered.Set();
                Gate?.Wait(TEST_TIMEOUT);
                DuringUpdate?.Invoke();

                Writes.Add(batch.IsHeartbeat);

                if (NextException != null)
                {
                    Exception exception = NextException;
                    NextException = null;
                    throw exception;
                }

                return Results.TryDequeue(out UpdateResult result) ? result : UpdateResult.Ok;
            }
            finally
            {
                IsWriting = false;
            }
        }

        public int RebindCount { get; private set; }
        public int RebindThreadId { get; private set; }
        public bool WasReboundWhileWriting { get; private set; }
        public Exception RebindException { get; set; }

        protected override void OnRebind()
        {
            RebindCount++;
            RebindThreadId = Environment.CurrentManagedThreadId;
            WasReboundWhileWriting = IsWriting;

            if (RebindException == null) return;

            Exception exception = RebindException;
            RebindException = null;
            throw exception;
        }

        public int DisposeCount { get; private set; }
        public Action Disposed { get; set; }

        protected override void OnDisposed()
        {
            DisposeCount++;
            WasDisposedWhileWriting = IsWriting;
            Disposed?.Invoke();
        }

        public void CommitAndSignal()
        {
            CommitOnly();
            Signal();
        }

        public void CommitOnly() => Commit(_output, _output, true);

        public bool NextWrite()
        {
            if (!Writes.TryTake(out bool isHeartbeat, TEST_TIMEOUT)) Assert.Fail("The queue was not written.");
            return isHeartbeat;
        }
    }

    private sealed class LoopProbe
    {
        private readonly BlockingCollection<TimeSpan?> _waits = new();

        public LoopProbe(DeviceUpdateLoop loop) => loop.Waiting += _waits.Add;

        public TimeSpan? NextWait()
        {
            if (!_waits.TryTake(out TimeSpan? wait, TEST_TIMEOUT)) Assert.Fail("The loop did not wait.");
            return wait;
        }
    }

    #endregion

    #region Tests

    [TestMethod]
    public void LoopsAndQueuesAreOwnedByCore()
    {
        Assert.IsEmpty(typeof(DeviceUpdateLoop).GetConstructors());
        Assert.IsFalse(typeof(IDisposable).IsAssignableFrom(typeof(DeviceUpdateLoop)));
        Assert.IsFalse(typeof(IAsyncDisposable).IsAssignableFrom(typeof(DeviceUpdateLoop)));
        Assert.IsFalse(typeof(IDisposable).IsAssignableFrom(typeof(UpdateQueue)));
    }

    [TestMethod]
    public async Task QueueIsDisposedOnce()
    {
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", new FakeTimeProvider()));
        LoopQueue queue = new(loop);

        await queue.DisposeAsync();
        await queue.DisposeAsync();

        Assert.AreEqual(1, queue.DisposeCount);
    }

    [TestMethod]
    public void ThreadStartsWithTheFirstSignal()
    {
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", new FakeTimeProvider()));
        LoopQueue queue = new(loop);

        Assert.IsFalse(loop.IsRunning);

        queue.CommitAndSignal();

        Assert.IsTrue(loop.IsRunning);
        queue.NextWrite();
    }

    [TestMethod]
    public void CommittedChangesAreWritten()
    {
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", new FakeTimeProvider()));
        LoopProbe probe = new(loop);
        LoopQueue queue = new(loop);

        queue.CommitAndSignal();

        Assert.IsFalse(queue.NextWrite());
        Assert.IsNull(probe.NextWait());
        Assert.IsEmpty(queue.Writes);
    }

    [TestMethod]
    public void PausedQueueIsWrittenAfterResume()
    {
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", new FakeTimeProvider()));
        LoopProbe probe = new(loop);
        LoopQueue queue = new(loop);

        queue.Pause();
        queue.CommitAndSignal();

        Assert.IsNull(probe.NextWait());
        Assert.IsEmpty(queue.Writes);

        queue.Resume();

        Assert.IsFalse(queue.NextWrite());
    }

    [TestMethod]
    public void ResumeResetsTheFailures()
    {
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", new FakeTimeProvider()));
        ConcurrentQueue<int> failures = new();
        loop.WriteFailed += (_, _, count) => failures.Enqueue(count);
        LoopQueue queue = new(loop);
        queue.Results.Enqueue(UpdateResult.Retry);
        queue.Results.Enqueue(UpdateResult.Retry);

        queue.CommitAndSignal();
        queue.NextWrite();
        queue.Pause();
        queue.Resume();

        // Without the reset the retry would wait for the retry delay
        queue.NextWrite();
        CollectionAssert.AreEqual(new[] { 1, 1 }, failures.ToArray());
    }

    [TestMethod]
    public void MinUpdateIntervalIsEnforced()
    {
        FakeTimeProvider time = new();
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", time) { MinUpdateInterval = TimeSpan.FromMilliseconds(100) });
        LoopProbe probe = new(loop);
        LoopQueue queue = new(loop);

        queue.CommitAndSignal();
        queue.NextWrite();
        Assert.IsNull(probe.NextWait());

        time.Advance(TimeSpan.FromMilliseconds(30));
        queue.CommitAndSignal();
        Assert.AreEqual(TimeSpan.FromMilliseconds(70), probe.NextWait());

        time.Advance(TimeSpan.FromMilliseconds(69));
        Assert.IsEmpty(queue.Writes);

        time.Advance(TimeSpan.FromMilliseconds(1));
        queue.NextWrite();
        Assert.IsNull(probe.NextWait());
    }

    [TestMethod]
    public void AShorterQueueIntervalWakesTheLoop()
    {
        FakeTimeProvider time = new();
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", time));
        LoopProbe probe = new(loop);
        LoopQueue queue = new(loop) { MinUpdateInterval = TimeSpan.FromSeconds(10) };

        queue.CommitAndSignal();
        queue.NextWrite();
        Assert.IsNull(probe.NextWait());

        queue.CommitAndSignal();
        Assert.AreEqual(TimeSpan.FromSeconds(10), probe.NextWait());

        queue.MinUpdateInterval = null;
        Assert.IsFalse(queue.NextWrite());
    }

    [TestMethod]
    [DataRow(100, null, 100)]
    [DataRow(100, 50, 100)]
    [DataRow(100, 200, 200)]
    [DataRow(0, 50, 50)]
    public void QueuesCanOnlyMakeTheIntervalLonger(int loopInterval, int? queueInterval, int expected)
    {
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", new FakeTimeProvider()) { MinUpdateInterval = TimeSpan.FromMilliseconds(loopInterval) });
        LoopProbe probe = new(loop);
        LoopQueue queue = new(loop) { MinUpdateInterval = queueInterval.HasValue ? TimeSpan.FromMilliseconds(queueInterval.Value) : null };

        queue.CommitAndSignal();
        queue.NextWrite();
        probe.NextWait();

        queue.CommitAndSignal();
        Assert.AreEqual(TimeSpan.FromMilliseconds(expected), probe.NextWait());
    }

    [TestMethod]
    public void HeartbeatIsSentAfterTheInterval()
    {
        FakeTimeProvider time = new();
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", time) { HeartbeatInterval = TimeSpan.FromSeconds(1) });
        LoopProbe probe = new(loop);
        LoopQueue queue = new(loop);

        queue.CommitAndSignal();
        Assert.IsFalse(queue.NextWrite());
        Assert.AreEqual(TimeSpan.FromSeconds(1), probe.NextWait());

        time.Advance(TimeSpan.FromSeconds(1));
        Assert.IsTrue(queue.NextWrite());
        Assert.AreEqual(TimeSpan.FromSeconds(1), probe.NextWait());
    }

    [TestMethod]
    public void NoHeartbeatBeforeTheFirstWrite()
    {
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", new FakeTimeProvider()) { HeartbeatInterval = TimeSpan.FromSeconds(1) });
        LoopProbe probe = new(loop);
        LoopQueue queue = new(loop);

        queue.Signal();

        Assert.IsNull(probe.NextWait());
        Assert.IsEmpty(queue.Writes);
    }

    [TestMethod]
    public void FailedWritesAreRetriedAfterTheRetryDelay()
    {
        FakeTimeProvider time = new();
        TestLogger logger = new();
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", time, logger));
        LoopProbe probe = new(loop);
        LoopQueue queue = new(loop);
        queue.Results.Enqueue(UpdateResult.Retry);

        queue.CommitAndSignal();
        queue.NextWrite();
        Assert.AreEqual(loop.RetryDelay, probe.NextWait());
        Assert.AreEqual(1, logger.Count(3010));

        time.Advance(loop.RetryDelay);
        queue.NextWrite();
        Assert.IsNull(probe.NextWait());
        Assert.AreEqual(1, logger.Count(3012));
    }

    [TestMethod]
    public void OnlyTheFirstFailureInARowIsLogged()
    {
        FakeTimeProvider time = new();
        TestLogger logger = new();
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", time, logger));
        LoopProbe probe = new(loop);
        LoopQueue queue = new(loop);
        queue.Results.Enqueue(UpdateResult.Retry);
        queue.Results.Enqueue(UpdateResult.DeviceGone);
        queue.Results.Enqueue(UpdateResult.Retry);

        queue.CommitAndSignal();
        for (int i = 0; i < 3; i++)
        {
            queue.NextWrite();
            probe.NextWait();
            time.Advance(loop.RetryDelay);
        }

        queue.NextWrite();
        probe.NextWait();
        Assert.AreEqual(1, logger.Count(3010));
        Assert.AreEqual(1, logger.Count(3012));
    }

    [TestMethod]
    public void ExceptionsDoNotStopTheLoop()
    {
        FakeTimeProvider time = new();
        TestLogger logger = new();
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", time, logger));
        LoopProbe probe = new(loop);
        LoopQueue queue = new(loop) { NextException = new InvalidOperationException() };

        queue.CommitAndSignal();
        queue.NextWrite();
        Assert.AreEqual(loop.RetryDelay, probe.NextWait());

        time.Advance(loop.RetryDelay);
        queue.NextWrite();
        Assert.IsNull(probe.NextWait());

        Assert.IsTrue(loop.IsRunning);
        Assert.AreEqual(1, logger.Count(3012));
        Assert.IsInstanceOfType<InvalidOperationException>(logger.Entries.Single(x => x.EventId == 3011).Exception);
    }

    [TestMethod]
    public void PassCompletedIsCalledOncePerPassThatWrote()
    {
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", new FakeTimeProvider()));
        int passes = 0;
        loop.PassCompleted = () =>
        {
            passes++;
            return UpdateResult.Ok;
        };
        LoopProbe probe = new(loop);
        LoopQueue first = new(loop);
        LoopQueue second = new(loop);

        first.CommitOnly();
        second.CommitOnly();
        first.Signal();

        first.NextWrite();
        second.NextWrite();
        Assert.IsNull(probe.NextWait());
        Assert.AreEqual(1, passes);

        // A signal without changes writes nothing
        first.Signal();
        Assert.IsNull(probe.NextWait());
        Assert.AreEqual(1, passes);
    }

    [TestMethod]
    public void PassCompletedNeedsASucceededWrite()
    {
        FakeTimeProvider time = new();
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", time));
        int passes = 0;
        loop.PassCompleted = () =>
        {
            passes++;
            return UpdateResult.Ok;
        };
        LoopProbe probe = new(loop);
        LoopQueue queue = new(loop);
        queue.Results.Enqueue(UpdateResult.Retry);

        queue.CommitAndSignal();
        queue.NextWrite();
        Assert.AreEqual(loop.RetryDelay, probe.NextWait());
        Assert.AreEqual(0, passes);

        time.Advance(loop.RetryDelay);
        queue.NextWrite();
        Assert.IsNull(probe.NextWait());
        Assert.AreEqual(1, passes);
    }

    [TestMethod]
    public void PassCompletedExceptionsAreLoggedOnceAndTheLoopContinues()
    {
        FakeTimeProvider time = new();
        TestLogger logger = new();
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", time, logger));
        int calls = 0;
        loop.PassCompleted = () => ++calls <= 2 ? throw new InvalidOperationException() : UpdateResult.Ok;
        LoopProbe probe = new(loop);
        LoopQueue queue = new(loop);

        // An exception counts as a retry, the queue is sent again
        queue.CommitAndSignal();
        for (int i = 0; i < 2; i++)
        {
            queue.NextWrite();
            Assert.AreEqual(loop.RetryDelay, probe.NextWait());
            time.Advance(loop.RetryDelay);
        }

        queue.NextWrite();
        Assert.IsNull(probe.NextWait());

        Assert.AreEqual(3, calls);
        Assert.IsInstanceOfType<InvalidOperationException>(logger.Entries.Single(x => x.EventId == 3013).Exception);
        Assert.AreEqual(1, logger.Count(3014));
        Assert.IsTrue(loop.IsRunning);
    }

    [TestMethod]
    public void AFailedPassSendsItsQueuesAgainAfterTheRetryDelay()
    {
        FakeTimeProvider time = new();
        TestLogger logger = new();
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", time, logger));
        ConcurrentQueue<(UpdateResult, int)> failures = new();
        loop.WriteFailed += (_, result, count) => failures.Enqueue((result, count));
        ConcurrentQueue<UpdateResult> results = new([UpdateResult.Retry]);
        loop.PassCompleted = () => results.TryDequeue(out UpdateResult result) ? result : UpdateResult.Ok;
        LoopProbe probe = new(loop);
        LoopQueue queue = new(loop);

        queue.CommitAndSignal();
        queue.NextWrite();
        Assert.AreEqual(loop.RetryDelay, probe.NextWait());
        CollectionAssert.AreEqual(new[] { (UpdateResult.Retry, 1) }, failures.ToArray());

        time.Advance(loop.RetryDelay);
        queue.NextWrite();
        Assert.IsNull(probe.NextWait());

        // The pass logs it, the queue itself never failed
        Assert.AreEqual(1, logger.Count(3015));
        Assert.AreEqual(1, logger.Count(3014));
        Assert.AreEqual(0, logger.Count(3010));
        Assert.AreEqual(0, logger.Count(3012));
    }

    [TestMethod]
    public void FailedPassesCountTowardsTheFailuresOfTheQueues()
    {
        FakeTimeProvider time = new();
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", time));
        ConcurrentQueue<int> failures = new();
        loop.WriteFailed += (_, _, count) => failures.Enqueue(count);
        ConcurrentQueue<UpdateResult> results = new([UpdateResult.Retry, UpdateResult.Retry, UpdateResult.Retry, UpdateResult.Ok, UpdateResult.Retry]);
        loop.PassCompleted = () => results.TryDequeue(out UpdateResult result) ? result : UpdateResult.Ok;
        LoopProbe probe = new(loop);
        LoopQueue queue = new(loop);

        // The writes succeed, but they only count once their pass completed
        queue.CommitAndSignal();
        for (int i = 0; i < 3; i++)
        {
            queue.NextWrite();
            Assert.AreEqual(loop.RetryDelay, probe.NextWait());
            time.Advance(loop.RetryDelay);
        }

        queue.NextWrite();
        Assert.IsNull(probe.NextWait());

        queue.CommitAndSignal();
        queue.NextWrite();
        probe.NextWait();

        CollectionAssert.AreEqual(new[] { 1, 2, 3, 1 }, failures.ToArray());
    }

    [TestMethod]
    public void ThePassResultCountsForEveryQueueWrittenInIt()
    {
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", new FakeTimeProvider()));
        ConcurrentQueue<(UpdateQueue, UpdateResult)> failures = new();
        loop.WriteFailed += (queue, result, _) => failures.Enqueue((queue, result));
        int calls = 0;
        loop.PassCompleted = () => ++calls == 1 ? UpdateResult.SessionLost : UpdateResult.Ok;
        LoopProbe probe = new(loop);
        LoopQueue written = new(loop);
        LoopQueue failed = new(loop);
        LoopQueue untouched = new(loop);
        failed.Results.Enqueue(UpdateResult.Retry);

        written.CommitOnly();
        failed.CommitOnly();
        written.Signal();

        written.NextWrite();
        failed.NextWrite();
        probe.NextWait();

        // The failed queue only counts its own failure
        CollectionAssert.AreEquivalent(new (UpdateQueue, UpdateResult)[] { (failed, UpdateResult.Retry), (written, UpdateResult.SessionLost) }, failures.ToArray());
        Assert.IsEmpty(untouched.Writes);
    }

    [TestMethod]
    public async Task StopAsyncWaitsForTheRunningWrite()
    {
        DeviceUpdateLoop loop = new("Test", new FakeTimeProvider());
        using ManualResetEventSlim gate = new();
        LoopQueue queue = new(loop) { Gate = gate };

        queue.CommitAndSignal();
        Assert.IsTrue(queue.Entered.Wait(TEST_TIMEOUT));

        Task stop = loop.StopAsync();
        Assert.IsFalse(stop.IsCompleted);

        gate.Set();
        await stop.WaitAsync(TEST_TIMEOUT);
        Assert.IsFalse(loop.IsRunning);
    }

    [TestMethod]
    public async Task StopAsyncFromTheLoopThreadDoesNotDeadlock()
    {
        DeviceUpdateLoop loop = new("Test", new FakeTimeProvider());
        bool? stopCompleted = null;
        LoopQueue queue = new(loop);
        queue.DuringUpdate = () => stopCompleted = loop.StopAsync().IsCompleted;

        queue.CommitAndSignal();
        queue.NextWrite();
        await loop.StopAsync().WaitAsync(TEST_TIMEOUT);

        Assert.IsTrue(stopCompleted);
        Assert.IsFalse(loop.IsRunning);
    }

    [TestMethod]
    public async Task SignalAfterStopIsIgnored()
    {
        DeviceUpdateLoop loop = new("Test", new FakeTimeProvider());
        LoopQueue queue = new(loop);

        await loop.StopAsync();
        queue.CommitAndSignal();

        Assert.IsFalse(loop.IsRunning);
        Assert.IsEmpty(queue.Writes);
    }

    [TestMethod]
    public void DisposeLogsAWarningIfTheLoopDoesNotStop()
    {
        TestLogger logger = new();
        DeviceUpdateLoop loop = new("Test", new FakeTimeProvider(), logger) { StopTimeout = TimeSpan.FromMilliseconds(10) };
        using ManualResetEventSlim gate = new();
        LoopQueue queue = new(loop) { Gate = gate };

        queue.CommitAndSignal();
        Assert.IsTrue(queue.Entered.Wait(TEST_TIMEOUT));

        loop.Dispose();
        Assert.AreEqual(1, logger.Count(3002));

        gate.Set();
    }

    [TestMethod]
    public async Task DisposingAQueueReleasesItAfterTheRunningWrite()
    {
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", new FakeTimeProvider()));
        using ManualResetEventSlim gate = new();
        LoopQueue queue = new(loop) { Gate = gate };

        queue.CommitAndSignal();
        Assert.IsTrue(queue.Entered.Wait(TEST_TIMEOUT));

        // The caller gets the task right away
        Task dispose = queue.DisposeAsync();
        await Task.Delay(50);
        Assert.IsFalse(dispose.IsCompleted);
        Assert.AreEqual(0, queue.DisposeCount);

        gate.Set();
        await dispose.WaitAsync(TEST_TIMEOUT);

        Assert.AreEqual(1, queue.DisposeCount);
        Assert.IsFalse(queue.WasDisposedWhileWriting);
    }

    [TestMethod]
    public async Task DisposedQueueIsNotWrittenByTheNextPass()
    {
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", new FakeTimeProvider()));
        LoopProbe probe = new(loop);
        LoopQueue queue = new(loop);

        await queue.DisposeAsync();
        queue.CommitAndSignal();

        Assert.IsNull(probe.NextWait());
        Assert.IsEmpty(queue.Writes);
    }

    [TestMethod]
    public async Task DisposingAQueueWaitsForThePassCompletion()
    {
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", new FakeTimeProvider()));
        using ManualResetEventSlim entered = new();
        using ManualResetEventSlim gate = new();
        bool isCompleting = false;
        loop.PassCompleted = () =>
        {
            isCompleting = true;
            entered.Set();
            gate.Wait(TEST_TIMEOUT);
            isCompleting = false;
            return UpdateResult.Ok;
        };
        LoopQueue queue = new(loop);
        bool wasCompleting = false;
        queue.Disposed = () => wasCompleting = isCompleting;

        queue.CommitAndSignal();
        Assert.IsTrue(entered.Wait(TEST_TIMEOUT));

        Task dispose = queue.DisposeAsync();
        await Task.Delay(50);
        Assert.IsFalse(dispose.IsCompleted);

        gate.Set();
        await dispose.WaitAsync(TEST_TIMEOUT);
        Assert.IsFalse(wasCompleting);
    }

    [TestMethod]
    public async Task PauseAndResumeDoNotWaitForTheRunningPass()
    {
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", new FakeTimeProvider()));
        using ManualResetEventSlim gate = new();
        bool isCompleted = false;
        loop.PassCompleted = () =>
        {
            isCompleted = true;
            return UpdateResult.Ok;
        };
        LoopQueue queue = new(loop) { Gate = gate };

        queue.CommitAndSignal();
        Assert.IsTrue(queue.Entered.Wait(TEST_TIMEOUT));

        queue.Pause();
        Assert.IsTrue(queue.IsPaused);
        queue.Resume();
        queue.Pause();

        // The pass is what the provider waits for before the SDK is released
        Task pass = loop.WaitForPassAsync();
        await Task.Delay(50);
        Assert.IsFalse(pass.IsCompleted);

        gate.Set();
        await pass.WaitAsync(TEST_TIMEOUT);
        Assert.IsTrue(isCompleted);
        Assert.IsTrue(queue.IsPaused);
    }

    [TestMethod]
    public void WithoutARunningPassThereIsNothingToWaitFor()
    {
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", new FakeTimeProvider()));
        LoopQueue queue = new(loop);
        Assert.IsTrue(loop.WaitForPassAsync().IsCompleted);

        queue.CommitAndSignal();
        queue.NextWrite();
        Assert.IsTrue(SpinWait.SpinUntil(() => loop.WaitForPassAsync().IsCompleted, TEST_TIMEOUT));
    }

    [TestMethod]
    public async Task WaitForWriteOnlyWaitsForAQueueTheRunningPassWrote()
    {
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", new FakeTimeProvider()));
        using ManualResetEventSlim gate = new();
        LoopQueue first = new(loop) { Gate = gate };
        LoopQueue second = new(loop);

        first.CommitAndSignal();
        Assert.IsTrue(first.Entered.Wait(TEST_TIMEOUT));
        second.Pause();
        second.CommitOnly();

        Task firstWrite = loop.WaitForWriteAsync(first);
        Assert.IsTrue(loop.WaitForWriteAsync(second).IsCompleted);
        await Task.Delay(50);
        Assert.IsFalse(firstWrite.IsCompleted);

        gate.Set();
        await firstWrite.WaitAsync(TEST_TIMEOUT);
        Assert.IsEmpty(second.Writes);
    }

    [TestMethod]
    public async Task PendingWritesAreWaitedForWithTheRateLimit()
    {
        FakeTimeProvider time = new();
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", time) { MinUpdateInterval = TimeSpan.FromMilliseconds(100) });
        LoopProbe probe = new(loop);
        LoopQueue queue = new(loop);
        Assert.IsTrue(loop.WaitForPendingWritesAsync(queue).IsCompleted);

        queue.CommitAndSignal();
        queue.NextWrite();
        Assert.IsNull(probe.NextWait());
        Assert.IsTrue(loop.WaitForPendingWritesAsync(queue).IsCompleted);

        queue.CommitAndSignal();
        Assert.AreEqual(TimeSpan.FromMilliseconds(100), probe.NextWait());
        Task written = loop.WaitForPendingWritesAsync(queue);
        Assert.IsFalse(written.IsCompleted);

        time.Advance(TimeSpan.FromMilliseconds(100));
        queue.NextWrite();
        await written.WaitAsync(TEST_TIMEOUT);
    }

    [TestMethod]
    public async Task ARunningWriteIsWaitedFor()
    {
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", new FakeTimeProvider()));
        using ManualResetEventSlim gate = new();
        LoopQueue queue = new(loop) { Gate = gate };

        queue.CommitAndSignal();
        Assert.IsTrue(queue.Entered.Wait(TEST_TIMEOUT));

        Task written = loop.WaitForPendingWritesAsync(queue);
        await Task.Delay(50);
        Assert.IsFalse(written.IsCompleted);

        gate.Set();
        await written.WaitAsync(TEST_TIMEOUT);
        Assert.HasCount(1, queue.Writes);
    }

    [TestMethod]
    public async Task ChangesCommittedDuringAWriteWaitForTheNextOne()
    {
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", new FakeTimeProvider()));
        using ManualResetEventSlim gate = new();
        LoopQueue queue = new(loop) { Gate = gate };

        queue.CommitAndSignal();
        Assert.IsTrue(queue.Entered.Wait(TEST_TIMEOUT));
        queue.CommitAndSignal();

        Task written = loop.WaitForPendingWritesAsync(queue);
        gate.Set();
        await written.WaitAsync(TEST_TIMEOUT);

        Assert.HasCount(2, queue.Writes);
    }

    [TestMethod]
    public async Task AFailedWriteIsNotTriedAgainForTheWait()
    {
        FakeTimeProvider time = new();
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", time) { MinUpdateInterval = TimeSpan.FromMilliseconds(100) });
        LoopProbe probe = new(loop);
        LoopQueue queue = new(loop);

        queue.CommitAndSignal();
        queue.NextWrite();
        Assert.IsNull(probe.NextWait());

        queue.Results.Enqueue(UpdateResult.Retry);
        queue.CommitAndSignal();
        probe.NextWait();
        Task written = loop.WaitForPendingWritesAsync(queue);

        time.Advance(TimeSpan.FromMilliseconds(100));
        queue.NextWrite();
        await written.WaitAsync(TEST_TIMEOUT);

        // The retry still sends them
        Assert.IsTrue(queue.HasPendingUpdate);
    }

    [TestMethod]
    public async Task AQueueThatIsNotWrittenAnymoreIsNotWaitedFor()
    {
        // Never signaled, so nothing is written
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", new FakeTimeProvider()));
        LoopQueue paused = new(loop);
        LoopQueue removed = new(loop);
        LoopQueue stopped = new(loop);
        paused.CommitOnly();
        removed.CommitOnly();
        stopped.CommitOnly();

        Task pausedWritten = loop.WaitForPendingWritesAsync(paused);
        Task removedWritten = loop.WaitForPendingWritesAsync(removed);
        Task stoppedWritten = loop.WaitForPendingWritesAsync(stopped);
        Assert.IsFalse(pausedWritten.IsCompleted || removedWritten.IsCompleted || stoppedWritten.IsCompleted);

        paused.Pause();
        await pausedWritten.WaitAsync(TEST_TIMEOUT);
        Assert.IsTrue(loop.WaitForPendingWritesAsync(paused).IsCompleted);

        await loop.UnregisterAsync(removed);
        await removedWritten.WaitAsync(TEST_TIMEOUT);

        await loop.StopAsync();
        await stoppedWritten.WaitAsync(TEST_TIMEOUT);
        Assert.IsTrue(loop.WaitForPendingWritesAsync(stopped).IsCompleted);
    }

    [TestMethod]
    public void RebindIsAppliedOnTheLoopThreadBeforeTheNextWrite()
    {
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", new FakeTimeProvider()));
        using ManualResetEventSlim gate = new();
        LoopQueue queue = new(loop) { Gate = gate };

        queue.CommitAndSignal();
        Assert.IsTrue(queue.Entered.Wait(TEST_TIMEOUT));

        // The running write keeps its transport
        queue.Rebind();
        Assert.AreEqual(0, queue.RebindCount);

        gate.Set();
        Assert.IsFalse(queue.NextWrite());
        Assert.IsFalse(queue.NextWrite());

        Assert.AreEqual(1, queue.RebindCount);
        Assert.AreEqual(queue.ThreadId, queue.RebindThreadId);
        Assert.IsFalse(queue.WasReboundWhileWriting);
    }

    [TestMethod]
    public void AFailedRebindIsTriedAgainBeforeTheNextWrite()
    {
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", new FakeTimeProvider()) { RetryDelay = TimeSpan.Zero });
        ConcurrentQueue<UpdateResult> failures = new();
        loop.WriteFailed += (_, result, _) => failures.Enqueue(result);
        LoopQueue queue = new(loop) { RebindException = new InvalidOperationException("Not ready.") };

        // A queue that never got a frame is not written after a rebind
        queue.CommitOnly();
        queue.Rebind();
        queue.NextWrite();

        CollectionAssert.AreEqual(new[] { UpdateResult.Retry }, failures.ToArray());
        Assert.AreEqual(2, queue.RebindCount);
    }

    [TestMethod]
    public void ARebindThatSendsNothingIsNoWrite()
    {
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", new FakeTimeProvider()) { HeartbeatInterval = TimeSpan.FromSeconds(1) });
        LoopProbe probe = new(loop);
        int passes = 0;
        int successes = 0;
        loop.PassCompleted = () =>
        {
            passes++;
            return UpdateResult.Ok;
        };
        loop.WriteSucceeded += _ => successes++;
        LoopQueue queue = new(loop);

        // The queue never got a frame, the rebind is applied but nothing is sent
        queue.Rebind();

        Assert.IsNull(probe.NextWait());
        Assert.AreEqual(1, queue.RebindCount);
        Assert.IsEmpty(queue.Writes);
        Assert.AreEqual(0, passes);
        Assert.AreEqual(0, successes);
    }

    [TestMethod]
    public void PauseOnTheLoopThreadDoesNotBlock()
    {
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", new FakeTimeProvider()));
        LoopQueue queue = new(loop);
        queue.DuringUpdate = queue.Pause;

        queue.CommitAndSignal();
        queue.NextWrite();

        Assert.IsTrue(queue.IsPaused);
    }

    [TestMethod]
    public void AFailedThreadIsLoggedAndTheNextSignalStartsANewOne()
    {
        TestLogger logger = new();
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", new FakeTimeProvider(), logger));
        int fail = 1;
        loop.Waiting += _ =>
        {
            if (Interlocked.Exchange(ref fail, 0) == 1) throw new InvalidOperationException("Broken handler.");
        };
        LoopQueue queue = new(loop);

        // Outside of the catch around the pass, without the last resort it would end the process
        queue.CommitAndSignal();
        queue.NextWrite();
        // The thread is marked as stopped before it logs, so a new one can start right away
        Assert.IsTrue(SpinWait.SpinUntil(() => !loop.IsRunning && (logger.Count(3004) > 0), TEST_TIMEOUT));
        Assert.AreEqual(1, logger.Count(3004));

        queue.CommitAndSignal();
        queue.NextWrite();
        Assert.IsTrue(loop.IsRunning);
    }

    [TestMethod]
    public void RegisteringOnADisposedLoopThrows()
    {
        DeviceUpdateLoop loop = new("Test", new FakeTimeProvider());
        loop.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => new LoopQueue(loop));
    }

    [TestMethod]
    public void InvalidSettingsThrow()
    {
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test"));

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => loop.MinUpdateInterval = TimeSpan.FromSeconds(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => loop.RetryDelay = TimeSpan.FromSeconds(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => loop.HeartbeatInterval = TimeSpan.Zero);
        Assert.ThrowsExactly<ArgumentException>(() => new DeviceUpdateLoop(" "));
    }

    #endregion

    #region Metrics

    [TestMethod]
    public void WriteIsCountedWithItsLedsAndDuration()
    {
        FakeTimeProvider time = new();
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", time));
        LoopProbe probe = new(loop);
        LoopQueue queue = new(loop) { Name = "metrics:write", DuringUpdate = () => time.Advance(TimeSpan.FromMilliseconds(2)) };
        using TestMeterListener listener = new();

        queue.CommitAndSignal();
        queue.NextWrite();
        probe.NextWait();

        // A signal without changes writes nothing
        queue.Signal();
        probe.NextWait();

        Assert.HasCount(1, listener.Tagged("rgbnet.device.writes", "device", "metrics:write"));
        Assert.AreEqual(SLOT_COUNT, listener.Tagged("rgbnet.device.leds.sent", "device", "metrics:write").Sum(x => x.Value));
        CollectionAssert.AreEqual(new[] { 0.002 }, listener.Tagged("rgbnet.device.write.duration", "device", "metrics:write").Select(x => x.Value).ToArray());
    }

    [TestMethod]
    public void HeartbeatIsCountedAsAWriteWithoutLeds()
    {
        FakeTimeProvider time = new();
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", time) { HeartbeatInterval = TimeSpan.FromSeconds(1) });
        LoopProbe probe = new(loop);
        LoopQueue queue = new(loop) { Name = "metrics:heartbeat" };
        using TestMeterListener listener = new();

        queue.CommitAndSignal();
        queue.NextWrite();
        probe.NextWait();
        time.Advance(TimeSpan.FromSeconds(1));
        Assert.IsTrue(queue.NextWrite());
        probe.NextWait();

        Assert.HasCount(2, listener.Tagged("rgbnet.device.writes", "device", "metrics:heartbeat"));
        CollectionAssert.AreEqual(new[] { (double)SLOT_COUNT }, listener.OnThread("rgbnet.device.leds.sent", queue.ThreadId).Select(x => x.Value).ToArray());
    }

    [TestMethod]
    public void FailedWritesAreCountedWithTheirResult()
    {
        FakeTimeProvider time = new();
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", time));
        LoopProbe probe = new(loop);
        LoopQueue queue = new(loop) { Name = "metrics:failure" };
        queue.Results.Enqueue(UpdateResult.Retry);
        using TestMeterListener listener = new();

        queue.CommitAndSignal();
        queue.NextWrite();
        probe.NextWait();
        queue.NextException = new InvalidOperationException();
        time.Advance(loop.RetryDelay);
        queue.NextWrite();
        probe.NextWait();
        time.Advance(loop.RetryDelay);
        queue.NextWrite();
        Assert.IsNull(probe.NextWait());

        // Failed writes are writes too
        Assert.HasCount(3, listener.Tagged("rgbnet.device.writes", "device", "metrics:failure"));
        CollectionAssert.AreEqual(new[] { "Retry", "Exception" }, listener.Tagged("rgbnet.device.write.failures", "device", "metrics:failure").Select(x => x.Tags["result"]).ToArray());
    }

    [TestMethod]
    public void FailedPassIsCountedForEveryQueueWrittenInIt()
    {
        FakeTimeProvider time = new();
        DeviceUpdateLoop loop = Own(new DeviceUpdateLoop("Test", time));
        int calls = 0;
        loop.PassCompleted = () => ++calls switch
        {
            1 => UpdateResult.Retry,
            2 => throw new InvalidOperationException(),
            _ => UpdateResult.Ok
        };
        LoopProbe probe = new(loop);
        LoopQueue first = new(loop) { Name = "metrics:pass1" };
        LoopQueue second = new(loop) { Name = "metrics:pass2" };
        using TestMeterListener listener = new();

        first.CommitOnly();
        second.CommitOnly();
        first.Signal();
        for (int i = 0; i < 2; i++)
        {
            first.NextWrite();
            second.NextWrite();
            Assert.AreEqual(loop.RetryDelay, probe.NextWait());
            time.Advance(loop.RetryDelay);
        }

        first.NextWrite();
        second.NextWrite();
        Assert.IsNull(probe.NextWait());

        foreach (string name in new[] { "metrics:pass1", "metrics:pass2" })
            CollectionAssert.AreEqual(new[] { "Retry", "Exception" }, listener.Tagged("rgbnet.device.write.failures", "device", name).Select(x => x.Tags["result"]).ToArray(), name);
    }

    #endregion
}
