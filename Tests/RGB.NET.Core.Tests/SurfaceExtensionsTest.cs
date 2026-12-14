using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core.Tests.TestDevices;

namespace RGB.NET.Core.Tests;

[TestClass]
public class SurfaceExtensionsTest
{
    #region Tests

    [TestMethod]
    public void FindDeviceFindsAttachedDevicesById()
    {
        using RGBSurface surface = new();
        TestDevice a = TestDevice.CreateRow(1, hardwareKey: "a");
        TestDevice b = TestDevice.CreateRow(1, hardwareKey: "b");
        surface.Attach(a);
        surface.Attach(b);

        Assert.AreSame(b, surface.FindDevice(new DeviceId("Test", "b")));
        Assert.IsNull(surface.FindDevice(new DeviceId("Test", "c")));
    }

    [TestMethod]
    public void GetDevicesFiltersByTypeAndDeviceType()
    {
        using RGBSurface surface = new();
        TestDevice device = TestDevice.CreateRow(1);
        surface.Attach(device);

        CollectionAssert.AreEqual(new[] { device }, surface.GetDevices<TestDevice>().ToArray());
        CollectionAssert.AreEqual(new IRGBDevice[] { device }, surface.GetDevices(RGBDeviceType.Unknown | RGBDeviceType.Keyboard).ToArray());
        Assert.IsEmpty(surface.GetDevices(RGBDeviceType.Keyboard));
    }

    [TestMethod]
    public void GetDevicesMatchesAnyOfTheTypes()
    {
        using RGBSurface surface = new();
        TestDevice combined = TestDevice.CreateRow(1, hardwareKey: "a", deviceType: RGBDeviceType.Keyboard | RGBDeviceType.Keypad);
        TestDevice none = TestDevice.CreateRow(1, hardwareKey: "b", deviceType: RGBDeviceType.None);
        surface.Attach(combined);
        surface.Attach(none);

        CollectionAssert.AreEqual(new IRGBDevice[] { combined }, surface.GetDevices(RGBDeviceType.Keyboard).ToArray());
        CollectionAssert.AreEqual(new IRGBDevice[] { combined }, surface.GetDevices(RGBDeviceType.All).ToArray());
        Assert.IsEmpty(surface.GetDevices(RGBDeviceType.Mouse));
    }

    [TestMethod]
    public void AlignDevicesPlacesThemInARow()
    {
        using RGBSurface surface = new();
        TestDevice a = TestDevice.CreateRow(2, hardwareKey: "a");
        TestDevice b = TestDevice.CreateRow(3, hardwareKey: "b");
        TestDevice c = TestDevice.CreateRow(1, hardwareKey: "c");
        b.Location = new Point(500, 300);
        surface.Attach(a);
        surface.Attach(b);
        surface.Attach(c);

        surface.AlignDevices(5);

        Assert.AreEqual(new Point(0, 0), a.Location);
        Assert.AreEqual(new Point(25, 0), b.Location);
        Assert.AreEqual(new Point(60, 0), c.Location);
    }

    [TestMethod]
    public void AlignDevicesUsesTheRotatedWidth()
    {
        using RGBSurface surface = new();
        TestDevice a = TestDevice.CreateRow(3, hardwareKey: "a");
        TestDevice b = TestDevice.CreateRow(1, hardwareKey: "b");
        a.Rotation = new Rotation(90);
        b.Location = new Point(500, 300);
        surface.Attach(a);
        surface.Attach(b);

        surface.AlignDevices(5);

        Assert.AreEqual(new Point(0, 0), a.Location);
        Assert.AreEqual(a.Location, a.Boundary.Location);
        Assert.AreEqual(10, a.Boundary.Size.Width, 1E-4f);
        Assert.AreEqual(15, b.Location.X, 1E-4f);
        Assert.AreEqual(0, b.Location.Y);
    }

    #endregion
}
