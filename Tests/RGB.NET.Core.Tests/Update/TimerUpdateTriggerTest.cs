using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Core.Tests.Update;

[TestClass]
public class TimerUpdateTriggerTest
{
    #region Constants

    private static readonly TimeSpan TIMEOUT = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan INTERVAL = TimeSpan.FromMilliseconds(10);

    #endregion

    #region Tests

    [TestMethod]
    public void FirstUpdateIsRequestedRightAway()
    {
        Probe probe = Probe.Create(INTERVAL);
        using TimerUpdateTrigger trigger = probe.Trigger;

        trigger.Start();

        Assert.AreEqual(TimeSpan.Zero, probe.NextFrame());
        Assert.AreEqual(INTERVAL, probe.NextWait());
        Assert.IsTrue(trigger.IsRunning);
    }

    [TestMethod]
    public void UpdatesArePacedByTheInterval()
    {
        Probe probe = Probe.Create(INTERVAL);
        using TimerUpdateTrigger trigger = probe.Trigger;
        trigger.Start();
        probe.NextFrame();
        probe.NextWait();

        probe.Time.Advance(TimeSpan.FromMilliseconds(4));
        Assert.AreEqual(0, probe.RemainingFrames);

        probe.Time.Advance(TimeSpan.FromMilliseconds(6));
        Assert.AreEqual(INTERVAL, probe.NextFrame());
        Assert.AreEqual(INTERVAL, probe.NextWait());

        probe.Time.Advance(INTERVAL);
        Assert.AreEqual(INTERVAL * 2, probe.NextFrame());
    }

    [TestMethod]
    public void UpdateDurationDoesntCauseDrift()
    {
        Probe probe = Probe.Create(INTERVAL);
        using TimerUpdateTrigger trigger = probe.Trigger;
        probe.FrameDurations.Enqueue(TimeSpan.FromMilliseconds(3));
        probe.FrameDurations.Enqueue(TimeSpan.FromMilliseconds(3));
        trigger.Start();

        Assert.AreEqual(TimeSpan.Zero, probe.NextFrame());
        Assert.AreEqual(TimeSpan.FromMilliseconds(7), probe.NextWait());
        Assert.AreEqual(TimeSpan.FromMilliseconds(3), trigger.LastFrameDuration);

        probe.Time.Advance(TimeSpan.FromMilliseconds(7));
        Assert.AreEqual(INTERVAL, probe.NextFrame());
        Assert.AreEqual(TimeSpan.FromMilliseconds(7), probe.NextWait());
        Assert.AreEqual(0, trigger.SkippedFrames);
    }

    [TestMethod]
    public void FallingBehindSkipsAndCountsFrames()
    {
        Probe probe = Probe.Create(INTERVAL);
        using TimerUpdateTrigger trigger = probe.Trigger;
        probe.FrameDurations.Enqueue(TimeSpan.FromMilliseconds(35));
        trigger.Start();

        Assert.AreEqual(TimeSpan.Zero, probe.NextFrame());

        // The deadlines at 10 and 20 are missed, the one at 30 is requested right away
        Assert.AreEqual(TimeSpan.FromMilliseconds(35), probe.NextFrame());
        Assert.AreEqual(2, trigger.SkippedFrames);

        Assert.AreEqual(TimeSpan.FromMilliseconds(5), probe.NextWait());
    }

    [TestMethod]
    public void SkippedFramesAreCountedInTheMetrics()
    {
        Probe probe = Probe.Create(INTERVAL);
        using TimerUpdateTrigger trigger = probe.Trigger;
        int triggerThread = 0;
        trigger.UpdateRequested += (_, _) => triggerThread = Environment.CurrentManagedThreadId;
        probe.FrameDurations.Enqueue(TimeSpan.FromMilliseconds(35));
        using TestMeterListener listener = new();
        trigger.Start();

        probe.NextFrame();
        probe.NextFrame();

        // Counted before the frame is requested
        TestMeterListener.Measurement[] skipped = listener.OnThread("rgbnet.frames.skipped", triggerThread);
        Assert.AreEqual(2, skipped.Sum(x => x.Value));
        Assert.IsTrue(skipped.All(x => Equals(x.Tags["trigger"], nameof(TimerUpdateTrigger))));
    }

    [TestMethod]
    public void FallingBehindLessThanAnIntervalCatchesUp()
    {
        Probe probe = Probe.Create(INTERVAL);
        using TimerUpdateTrigger trigger = probe.Trigger;
        probe.FrameDurations.Enqueue(TimeSpan.FromMilliseconds(15));
        trigger.Start();

        Assert.AreEqual(TimeSpan.Zero, probe.NextFrame());
        Assert.AreEqual(TimeSpan.FromMilliseconds(15), probe.NextFrame());
        Assert.AreEqual(TimeSpan.FromMilliseconds(5), probe.NextWait());
        Assert.AreEqual(0, trigger.SkippedFrames);
    }

    [TestMethod]
    public void ShorterIntervalIsUsedRightAway()
    {
        Probe probe = Probe.Create(TimeSpan.FromSeconds(1));
        using TimerUpdateTrigger trigger = probe.Trigger;
        trigger.Start();
        probe.NextFrame();
        probe.NextWait();

        trigger.Interval = INTERVAL;

        Assert.AreEqual(INTERVAL, probe.NextWait());
        probe.Time.Advance(INTERVAL);
        Assert.AreEqual(INTERVAL, probe.NextFrame());
    }

    [TestMethod]
    public void IntervalChangeAfterTheNewDeadlineRequestsRightAwayWithoutSkipping()
    {
        Probe probe = Probe.Create(TimeSpan.FromSeconds(1));
        using TimerUpdateTrigger trigger = probe.Trigger;
        trigger.Start();
        probe.NextFrame();
        probe.NextWait();
        probe.Time.Advance(TimeSpan.FromMilliseconds(500));

        trigger.Interval = INTERVAL;

        Assert.AreEqual(TimeSpan.FromMilliseconds(500), probe.NextFrame());
        Assert.AreEqual(INTERVAL, probe.NextWait());
        Assert.AreEqual(0, trigger.SkippedFrames);
    }

    [TestMethod]
    public async Task StopAsyncWhileWaitingStopsTheTrigger()
    {
        Probe probe = Probe.Create(INTERVAL);
        await using TimerUpdateTrigger trigger = probe.Trigger;
        trigger.Start();
        probe.NextFrame();
        probe.NextWait();

        await trigger.StopAsync().WaitAsync(TIMEOUT);
        probe.Time.Advance(INTERVAL * 5);

        Assert.IsFalse(trigger.IsRunning);
        Assert.AreEqual(0, probe.RemainingFrames);
    }

    [TestMethod]
    public async Task RestartRequestsRightAway()
    {
        Probe probe = Probe.Create(INTERVAL);
        await using TimerUpdateTrigger trigger = probe.Trigger;
        trigger.Start();
        probe.NextFrame();
        probe.NextWait();
        await trigger.StopAsync().WaitAsync(TIMEOUT);
        probe.Time.Advance(TimeSpan.FromMilliseconds(3));

        trigger.Start();

        Assert.AreEqual(TimeSpan.FromMilliseconds(3), probe.NextFrame());
        Assert.AreEqual(INTERVAL, probe.NextWait());
    }

    [TestMethod]
    public void FailingHandlerDoesntStopTheTrigger()
    {
        TestLogger logger = new();
        FakeTimeProvider time = new();
        using TimerUpdateTrigger trigger = new(INTERVAL, time, logger);
        int calls = 0;
        trigger.UpdateRequested += (IUpdateTrigger _, UpdateRequest _) =>
        {
            if (Interlocked.Increment(ref calls) == 1)
                throw new InvalidOperationException("Test");
        };
        Probe probe = new(trigger, time);
        trigger.Start();

        probe.NextWait();
        time.Advance(INTERVAL);

        Assert.AreEqual(INTERVAL, probe.NextFrame());
        Assert.AreEqual(1, logger.Count(1500));
    }

    [TestMethod]
    public void StopFromTheUpdateDoesntBlock()
    {
        FakeTimeProvider time = new();
        using TimerUpdateTrigger trigger = new(INTERVAL, time);
        trigger.UpdateRequested += (IUpdateTrigger sender, UpdateRequest _) => sender.Stop();
        Probe probe = new(trigger, time);

        trigger.Start();

        probe.NextFrame();
        Assert.IsFalse(trigger.IsRunning);
        time.Advance(INTERVAL * 5);
        Assert.AreEqual(0, probe.RemainingFrames);
    }

    [TestMethod]
    public void DisposeFromTheUpdateDoesntBlock()
    {
        FakeTimeProvider time = new();
        TimerUpdateTrigger trigger = new(INTERVAL, time);
        trigger.UpdateRequested += (IUpdateTrigger sender, UpdateRequest _) => sender.Dispose();
        Probe probe = new(trigger, time);

        trigger.Start();

        probe.NextFrame();
        Assert.IsFalse(trigger.IsRunning);
        Assert.ThrowsExactly<ObjectDisposedException>(trigger.Start);
    }

    [TestMethod]
    public void FromRateCalculatesTheInterval()
    {
        using TimerUpdateTrigger trigger = TimerUpdateTrigger.FromRate(30);

        Assert.AreEqual(TimeSpan.FromTicks(333_333), trigger.Interval);
        Assert.AreEqual(TimeSpan.FromMilliseconds(20), TimerUpdateTrigger.FromRate(50).Interval);
    }

    [TestMethod]
    public void InvalidIntervalsAreRejected()
    {
        using TimerUpdateTrigger trigger = new(INTERVAL);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => trigger.Interval = TimeSpan.Zero);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TimerUpdateTrigger(TimeSpan.FromMilliseconds(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TimerUpdateTrigger.FromRate(0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TimerUpdateTrigger.FromRate(double.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TimerUpdateTrigger.FromRate(double.PositiveInfinity));
    }

    [TestMethod]
    public async Task SystemClockRequestsUpdates()
    {
        // Only checks that the platform wait works, the timing is not asserted
        await using TimerUpdateTrigger trigger = new(TimeSpan.FromMilliseconds(1));
        using CountdownEvent frames = new(3);
        trigger.UpdateRequested += (IUpdateTrigger _, UpdateRequest _) =>
        {
            if (!frames.IsSet)
                frames.Signal();
        };

        trigger.Start();

        Assert.IsTrue(frames.Wait(TIMEOUT));
        Assert.AreEqual(OperatingSystem.IsWindows(), trigger.IsHighResolution);
    }

    #endregion

    /// <summary>
    /// Records the frames and waits of a trigger on a fake clock. Frames are recorded relative to the start time.
    /// </summary>
    private sealed class Probe
    {
        #region Properties & Fields

        private readonly DateTimeOffset _start;
        private readonly BlockingCollection<TimeSpan> _frames = [];
        private readonly BlockingCollection<TimeSpan> _waits = [];

        public TimerUpdateTrigger Trigger { get; }
        public FakeTimeProvider Time { get; }

        /// <summary>
        /// The time the next frames take, advanced on the fake clock inside the update.
        /// </summary>
        public ConcurrentQueue<TimeSpan> FrameDurations { get; } = new();

        public int RemainingFrames => _frames.Count;

        #endregion

        #region Constructors

        public Probe(TimerUpdateTrigger trigger, FakeTimeProvider time)
        {
            this.Trigger = trigger;
            this.Time = time;
            this._start = Time.GetUtcNow();

            trigger.UpdateRequested += (IUpdateTrigger _, UpdateRequest _) =>
            {
                _frames.Add(Time.GetUtcNow() - _start);
                if (FrameDurations.TryDequeue(out TimeSpan duration))
                    Time.Advance(duration);
            };
            trigger.Waiting += _waits.Add;
        }

        #endregion

        #region Methods

        public static Probe Create(TimeSpan interval)
        {
            FakeTimeProvider time = new();
            return new Probe(new TimerUpdateTrigger(interval, time), time);
        }

        public TimeSpan NextFrame()
        {
            Assert.IsTrue(_frames.TryTake(out TimeSpan frame, TIMEOUT), "No update was requested.");
            return frame;
        }

        public TimeSpan NextWait()
        {
            Assert.IsTrue(_waits.TryTake(out TimeSpan wait, TIMEOUT), "The trigger did not wait.");
            return wait;
        }

        #endregion
    }
}
