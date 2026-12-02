using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Core.Tests.Devices;

[TestClass]
public class RGBDeviceTypeTest
{
    [TestMethod]
    public void TypesAreSingleBits()
    {
        RGBDeviceType[] types = [.. Enum.GetValues<RGBDeviceType>().Where(type => type is not (RGBDeviceType.None or RGBDeviceType.All))];

        foreach (RGBDeviceType type in types)
            Assert.AreEqual(1, int.PopCount((int)type), type.ToString());

        Assert.AreEqual(types.Length, types.Distinct().Count());
    }
}
