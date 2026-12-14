using System.Collections.Immutable;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Tests.TestDevices;

namespace RGB.NET.Core.Tests.Leds;

[TestClass]
public class LedsChangedEventArgsTest
{
    #region Tests

    [TestMethod]
    public void DefaultArraysAreEmpty()
    {
        LedsChangedEventArgs args = new(TestDevice.CreateRow(1), default, default);

        Assert.IsFalse(args.Added.IsDefault);
        Assert.IsFalse(args.Removed.IsDefault);
        Assert.IsEmpty(args.Added);
        Assert.IsEmpty(args.Removed);
    }

    [TestMethod]
    public void ArraysAreKept()
    {
        TestDevice device = TestDevice.CreateRow(2);
        ImmutableArray<Led> added = [device.Leds[0]];
        ImmutableArray<Led> removed = [device.Leds[1]];

        LedsChangedEventArgs args = new(device, added, removed);

        Assert.AreEqual(added, args.Added);
        Assert.AreEqual(removed, args.Removed);
    }

    #endregion
}
