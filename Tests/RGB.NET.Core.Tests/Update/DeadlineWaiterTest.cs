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

    // only used to check that a wait doesn't end, a broken wait ends far earlier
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

    #endregion
}
