using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Core.Tests.Update;

[TestClass]
public class DeadlineWaiterTest
{
    #region Constants

    private static readonly TimeSpan TIMEOUT = TimeSpan.FromSeconds(10);

    // Only used to check that a wait does not end, a broken wait ends far earlier
    private static readonly TimeSpan BLOCK_CHECK = TimeSpan.FromMilliseconds(100);

    #endregion

    #region Tests

    [TestMethod]
    public void InfiniteArmOnlyEndsOnWake()
    {
        using DeadlineWaiter waiter = new(TimeProvider.System);
        waiter.Arm(TimeSpan.FromMilliseconds(1));
        waiter.Arm(Timeout.InfiniteTimeSpan);

        Task wait = Task.Run(waiter.Wait);
        Assert.IsFalse(wait.Wait(BLOCK_CHECK));

        waiter.Wake();
        Assert.IsTrue(wait.Wait(TIMEOUT));
    }

    [TestMethod]
    public void TheTimerIsCreatedByTheFirstTimeout()
    {
        using DeadlineWaiter waiter = new(TimeProvider.System);
        waiter.Arm(Timeout.InfiniteTimeSpan);
        Assert.IsFalse(waiter.IsHighResolution);

        waiter.Arm(TimeSpan.FromMilliseconds(1));
        Assert.AreEqual(OperatingSystem.IsWindows(), waiter.IsHighResolution);
        Assert.IsTrue(Task.Run(waiter.Wait).Wait(TIMEOUT));
    }

    [TestMethod]
    public void WakeBeforeWaitIsKept()
    {
        using DeadlineWaiter waiter = new(TimeProvider.System);
        waiter.Arm(Timeout.InfiniteTimeSpan);

        waiter.Wake();

        Assert.IsTrue(Task.Run(waiter.Wait).Wait(TIMEOUT));
    }

    [TestMethod]
    public void ResetDropsAnEarlierWake()
    {
        using DeadlineWaiter waiter = new(TimeProvider.System);
        waiter.Arm(Timeout.InfiniteTimeSpan);
        waiter.Wake();

        waiter.Reset();

        Task wait = Task.Run(waiter.Wait);
        Assert.IsFalse(wait.Wait(BLOCK_CHECK));

        waiter.Wake();
        Assert.IsTrue(wait.Wait(TIMEOUT));
    }

    [TestMethod]
    public void WakeAfterAWaitEndsTheNextOne()
    {
        using DeadlineWaiter waiter = new(TimeProvider.System);
        waiter.Arm(Timeout.InfiniteTimeSpan);
        waiter.Wake();
        waiter.Wait();

        // Without a reset in between, like the timer trigger
        Task wait = Task.Run(waiter.Wait);
        Assert.IsFalse(wait.Wait(BLOCK_CHECK));

        waiter.Wake();
        Assert.IsTrue(wait.Wait(TIMEOUT));
    }

    [TestMethod]
    public void RepeatedWakesEndOneWait()
    {
        using DeadlineWaiter waiter = new(TimeProvider.System);
        waiter.Arm(Timeout.InfiniteTimeSpan);
        waiter.Wake();
        waiter.Wake();
        waiter.Wake();

        waiter.Wait();

        Task wait = Task.Run(waiter.Wait);
        Assert.IsFalse(wait.Wait(BLOCK_CHECK));

        waiter.Wake();
        Assert.IsTrue(wait.Wait(TIMEOUT));
    }

    [TestMethod]
    public void WakesFromManyThreadsAreNotLost()
    {
        const int COUNT = 100000;

        using DeadlineWaiter waiter = new(TimeProvider.System);
        waiter.Arm(Timeout.InfiniteTimeSpan);
        int work = 0;

        // Like the update loop: reset, take the work, wait if there was none
        Task consumer = Task.Run(() =>
        {
            int done = 0;
            while (done < COUNT)
            {
                waiter.Reset();
                int taken = Interlocked.Exchange(ref work, 0);
                if (taken > 0)
                    done += taken;
                else
                    waiter.Wait();
            }
        });

        Parallel.For(0, COUNT, _ =>
        {
            Interlocked.Increment(ref work);
            waiter.Wake();
        });

        Assert.IsTrue(consumer.Wait(TIMEOUT), "A wake was lost.");
    }

    #endregion
}
