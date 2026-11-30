using System;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Core.Tests.Devices;

[TestClass]
public class RGBDeviceProviderOptionsTest
{
    #region Tests

    [TestMethod]
    public void Defaults()
    {
        RGBDeviceProviderOptions options = new();

        Assert.AreEqual(RGBDeviceType.All, options.DeviceTypes);
        Assert.IsNull(options.DeviceFilter);
        Assert.AreEqual(TimeSpan.FromSeconds(10), options.StartTimeout);
        Assert.IsNull(options.MinUpdateInterval);
        Assert.AreSame(TimeProvider.System, options.TimeProvider);

        Assert.IsTrue(options.Watch.Enabled);
        Assert.AreEqual(TimeSpan.FromSeconds(2), options.Watch.PollInterval);
        Assert.AreEqual(TimeSpan.FromSeconds(30), options.Watch.FallbackPollInterval);
        Assert.AreEqual(TimeSpan.FromMilliseconds(250), options.Watch.Debounce);
        Assert.AreEqual(Timeout.InfiniteTimeSpan, options.Watch.RemoveAfter);
        Assert.AreEqual(3, options.Watch.FailuresUntilDisconnected);

        Assert.IsTrue(options.SessionRetry.Enabled);
        Assert.AreEqual(TimeSpan.FromSeconds(1), options.SessionRetry.InitialDelay);
        Assert.AreEqual(2, options.SessionRetry.Multiplier);
        Assert.AreEqual(TimeSpan.FromSeconds(30), options.SessionRetry.MaxDelay);
    }

    #endregion
}
