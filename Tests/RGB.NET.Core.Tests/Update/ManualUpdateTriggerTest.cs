using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Core.Tests.Update;

[TestClass]
public class ManualUpdateTriggerTest
{
    #region Constants

    private static readonly TimeSpan TIMEOUT = TimeSpan.FromSeconds(10);

    #endregion

    #region Tests

    [TestMethod]
    public void RequestIsRaisedOnTheTriggerThread()
    {
        using ManualUpdateTrigger trigger = new();
        Recorder recorder = new(trigger);
        trigger.Start();

        trigger.Request(UpdateFlags.FlushLeds);

        (IUpdateTrigger sender, UpdateFlags flags, Thread thread) = recorder.Next();
        Assert.AreSame(trigger, sender);
        Assert.AreEqual(UpdateFlags.FlushLeds, flags);
        Assert.AreNotSame(Thread.CurrentThread, thread);
    }

    [TestMethod]
    public void RequestBeforeStartIsRaisedAfterStart()
    {
        using ManualUpdateTrigger trigger = new();
        Recorder recorder = new(trigger);

        trigger.Request(UpdateFlags.SkipRender);
        Assert.IsFalse(trigger.IsRunning);

        trigger.Start();

        Assert.IsTrue(trigger.IsRunning);
        Assert.AreEqual(UpdateFlags.SkipRender, recorder.Next().flags);
    }

    [TestMethod]
    public async Task RequestsWhileUpdatingAreMergedIntoOne()
    {
        ManualUpdateTrigger trigger = new();
        using ManualResetEventSlim release = new(false);
        using ManualResetEventSlim entered = new(false);
        Recorder recorder = new(trigger, () =>
        {
            entered.Set();
            release.Wait(TIMEOUT);
        });
        trigger.Start();

        trigger.Request();
        Assert.IsTrue(entered.Wait(TIMEOUT));
        trigger.Request(UpdateFlags.FlushLeds);
        trigger.Request(UpdateFlags.SkipRender);
        trigger.Request();
        release.Set();

        Assert.AreEqual(UpdateFlags.None, recorder.Next().flags);
        Assert.AreEqual(UpdateFlags.FlushLeds | UpdateFlags.SkipRender, recorder.Next().flags);

        await trigger.DisposeAsync();
        Assert.AreEqual(0, recorder.Remaining);
    }

    [TestMethod]
    public void AppDefinedFlagsArePassedThrough()
    {
        using ManualUpdateTrigger trigger = new();
        Recorder recorder = new(trigger);
        trigger.Start();

        UpdateFlags custom = (UpdateFlags)(1 << 16) | (UpdateFlags)(1 << 31) | UpdateFlags.SkipCommit;
        trigger.Request(custom);

        Assert.AreEqual(custom, recorder.Next().flags);
    }

    [TestMethod]
    public async Task StopAsyncCompletesAfterTheLastUpdateReturned()
    {
        ManualUpdateTrigger trigger = new();
        using ManualResetEventSlim release = new(false);
        using ManualResetEventSlim entered = new(false);
        bool hasReturned = false;
        trigger.UpdateRequested += (IUpdateTrigger _, UpdateRequest _) =>
        {
            entered.Set();
            release.Wait(TIMEOUT);
            hasReturned = true;
        };
        trigger.Start();
        trigger.Request();
        Assert.IsTrue(entered.Wait(TIMEOUT));

        Task stop = trigger.StopAsync();
        Assert.IsFalse(trigger.IsRunning);
        Assert.IsFalse(stop.IsCompleted);

        release.Set();
        await stop.WaitAsync(TIMEOUT);

        Assert.IsTrue(hasReturned);
    }

    [TestMethod]
    public async Task StopBlocksUntilTheLastUpdateReturned()
    {
        ManualUpdateTrigger trigger = new();
        using ManualResetEventSlim release = new(false);
        using ManualResetEventSlim entered = new(false);
        bool hasReturned = false;
        trigger.UpdateRequested += (IUpdateTrigger _, UpdateRequest _) =>
        {
            entered.Set();
            release.Wait(TIMEOUT);
            hasReturned = true;
        };
        trigger.Start();
        trigger.Request();
        Assert.IsTrue(entered.Wait(TIMEOUT));

        Task stop = Task.Run(trigger.Stop);
        await Task.Delay(50);
        Assert.IsFalse(stop.IsCompleted);

        release.Set();
        await stop.WaitAsync(TIMEOUT);

        Assert.IsTrue(hasReturned);
        Assert.IsFalse(trigger.IsRunning);
    }

    [TestMethod]
    public void StopFromAnUpdateRequestDoesntBlock()
    {
        using ManualUpdateTrigger trigger = new();
        using ManualResetEventSlim stopped = new(false);
        trigger.UpdateRequested += (IUpdateTrigger sender, UpdateRequest _) =>
        {
            sender.Stop();
            stopped.Set();
        };
        trigger.Start();

        trigger.Request();

        Assert.IsTrue(stopped.Wait(TIMEOUT));
        Assert.IsFalse(trigger.IsRunning);
    }

    [TestMethod]
    public async Task RequestAfterStopIsRaisedAfterRestart()
    {
        using ManualUpdateTrigger trigger = new();
        Recorder recorder = new(trigger);
        trigger.Start();
        await trigger.StopAsync().WaitAsync(TIMEOUT);

        trigger.Request(UpdateFlags.FlushLeds);
        Assert.AreEqual(0, recorder.Remaining);

        trigger.Start();

        Assert.AreEqual(UpdateFlags.FlushLeds, recorder.Next().flags);
    }

    [TestMethod]
    public void FailingHandlerDoesntStopTheTrigger()
    {
        TestLogger logger = new();
        using ManualUpdateTrigger trigger = new(logger);
        using ManualResetEventSlim thrown = new(false);
        trigger.UpdateRequested += (IUpdateTrigger _, UpdateRequest _) =>
        {
            if (thrown.IsSet) return;

            thrown.Set();
            throw new InvalidOperationException("Test");
        };
        // Is not called for the request that throws
        Recorder recorder = new(trigger);
        trigger.Start();

        trigger.Request();
        Assert.IsTrue(thrown.Wait(TIMEOUT));
        trigger.Request(UpdateFlags.FlushLeds);

        Assert.AreEqual(UpdateFlags.FlushLeds, recorder.Next().flags);
        Assert.IsTrue(trigger.IsRunning);
        Assert.AreEqual(1, logger.Count(1500));
    }

    [TestMethod]
    public void DisposeFromTheUpdateDoesntBlock()
    {
        ManualUpdateTrigger trigger = new();
        trigger.UpdateRequested += (IUpdateTrigger sender, UpdateRequest _) => sender.Dispose();
        Recorder recorder = new(trigger);
        trigger.Start();

        trigger.Request();

        recorder.Next();
        Assert.IsFalse(trigger.IsRunning);
        Assert.ThrowsExactly<ObjectDisposedException>(trigger.Start);
    }

    [TestMethod]
    public async Task StartAfterDisposeThrows()
    {
        ManualUpdateTrigger trigger = new();
        trigger.Start();

        await trigger.DisposeAsync();

        Assert.IsFalse(trigger.IsRunning);
        Assert.ThrowsExactly<ObjectDisposedException>(trigger.Start);
    }

    #endregion

    private sealed class Recorder
    {
        #region Properties & Fields

        private readonly BlockingCollection<(IUpdateTrigger sender, UpdateFlags flags, Thread thread)> _requests = [];

        public int Remaining => _requests.Count;

        #endregion

        #region Constructors

        public Recorder(IUpdateTrigger trigger, Action onRequest = null)
        {
            trigger.UpdateRequested += (IUpdateTrigger sender, UpdateRequest request) =>
            {
                _requests.Add((sender, request.Flags, Thread.CurrentThread));
                onRequest?.Invoke();
            };
        }

        #endregion

        #region Methods

        public (IUpdateTrigger sender, UpdateFlags flags, Thread thread) Next()
        {
            Assert.IsTrue(_requests.TryTake(out (IUpdateTrigger, UpdateFlags, Thread) request, TIMEOUT), "No update was requested.");
            return request;
        }

        #endregion
    }
}
