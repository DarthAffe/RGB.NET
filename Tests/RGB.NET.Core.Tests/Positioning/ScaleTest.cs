using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Tests.TestDevices;

namespace RGB.NET.Core.Tests.Positioning;

[TestClass]
public class ScaleTest
{
    [TestMethod]
    public void DefaultIsZero()
    {
        Scale scale = default;

        Assert.AreEqual(0, scale.Horizontal);
        Assert.AreEqual(0, scale.Vertical);
    }

    [TestMethod]
    public void UniformConstructor()
    {
        Scale scale = new(2);

        Assert.AreEqual(new Scale(2, 2), scale);
    }

    [TestMethod]
    public void DeviceStartsUnscaled() => Assert.AreEqual(new Scale(1), TestDevice.Create(_ => { }).Scale);

    [TestMethod]
    public void EqualsIsExact()
    {
        Scale scale1 = new(1, 0);
        Scale scale2 = new(1, 5E-8f);

        Assert.AreNotEqual(scale1, scale2);
        Assert.IsTrue(scale1.IsCloseTo(scale2));
    }

    [TestMethod]
    public void EqualScalesHaveEqualHashCodes() => Assert.AreEqual(new Scale(1.5f, 2).GetHashCode(), new Scale(1.5f, 2).GetHashCode());

    [TestMethod]
    public void ToStringTest() => Assert.AreEqual("[Horizontal: 1, Vertical: 2]", new Scale(1, 2).ToString());
}
