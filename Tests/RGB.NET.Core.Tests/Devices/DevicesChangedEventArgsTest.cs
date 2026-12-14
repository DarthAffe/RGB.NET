using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Core.Tests.Devices;

[TestClass]
public class DevicesChangedEventArgsTest
{
    #region Tests

    [TestMethod]
    public void DefaultArraysBecomeEmpty()
    {
        DevicesChangedEventArgs args = new(default, default);

        Assert.IsFalse(args.Added.IsDefault);
        Assert.IsFalse(args.Removed.IsDefault);
        Assert.IsEmpty(args.Added);
        Assert.IsEmpty(args.Removed);
    }

    #endregion
}
