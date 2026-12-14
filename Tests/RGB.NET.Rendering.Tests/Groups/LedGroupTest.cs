using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;

namespace RGB.NET.Rendering.Tests.Groups;

[TestClass]
public class LedGroupTest
{
    private static readonly Color RED = new(1f, 1, 0, 0);

    private static (RGBSurface surface, TestDevice device) CreateSurface(int ledCount = 3)
    {
        RGBSurface surface = new();
        TestDevice device = TestDevice.CreateRow(ledCount);
        surface.Attach(device);
        return (surface, device);
    }

    [TestMethod]
    public void ListLedGroupAddsEveryLedOnce()
    {
        TestDevice device = TestDevice.CreateRow(3);
        ListLedGroup group = new();

        Assert.IsTrue(group.Add(device.Leds[1]));
        Assert.IsFalse(group.Add(device.Leds[1]));
        Assert.AreEqual(2, group.Add([device.Leds[0], device.Leds[1], device.Leds[2]]));

        CollectionAssert.AreEqual(new[] { device.Leds[1], device.Leds[0], device.Leds[2] }, group.Leds);
        Assert.IsTrue(group.Contains(device.Leds[0]));
    }

    [TestMethod]
    public void ListLedGroupRemovesLeds()
    {
        TestDevice device = TestDevice.CreateRow(4);
        ListLedGroup group = new(null, device.Leds);

        Assert.IsTrue(group.Remove(device.Leds[0]));
        Assert.IsFalse(group.Remove(device.Leds[0]));
        Assert.AreEqual(1, group.Remove([device.Leds[0], device.Leds[2]]));

        CollectionAssert.AreEqual(new[] { device.Leds[1], device.Leds[3] }, group.Leds);
        Assert.IsFalse(group.Contains(device.Leds[2]));

        group.Clear();
        Assert.IsEmpty(group.Leds);
    }

    [TestMethod]
    public void ListLedGroupSnapshotIsStableWithoutChanges()
    {
        TestDevice device = TestDevice.CreateRow(2);
        ListLedGroup group = new(null, device.Leds);

        Assert.IsTrue(group.Leds == group.Leds);
    }

    [TestMethod]
    public void SurfaceLedGroupFollowsDevices()
    {
        (RGBSurface surface, TestDevice device) = CreateSurface(2);
        SurfaceLedGroup group = new(surface) { Brush = new SolidColorBrush(RED) };
        Assert.HasCount(2, group.Leds);

        TestDevice other = TestDevice.CreateRow(3, "other");
        surface.Attach(other);
        surface.Update(UpdateFlags.SkipCommit);

        Assert.HasCount(5, group.Leds);
        Assert.AreEqual(RED, other.Leds[2].Color);

        surface.Detach(device);
        Assert.HasCount(3, group.Leds);

        group.Detach();
        Assert.IsEmpty(group.Leds);
    }

    [TestMethod]
    public void RectangleLedGroupUsesMinOverlap()
    {
        (RGBSurface surface, TestDevice device) = CreateSurface();
        RectangleLedGroup group = new(surface, new Rectangle(0, 0, 15, 10));

        CollectionAssert.AreEqual(new[] { device.Leds[0], device.Leds[1] }, group.Leds);

        group.MinOverlap = 0.6f;
        CollectionAssert.AreEqual(new[] { device.Leds[0] }, group.Leds);

        // 0 is any overlap, not every LED
        group.MinOverlap = 0;
        CollectionAssert.AreEqual(new[] { device.Leds[0], device.Leds[1] }, group.Leds);
    }

    [TestMethod]
    public void RectangleLedGroupFollowsLayout()
    {
        (RGBSurface surface, TestDevice device) = CreateSurface();
        RectangleLedGroup group = new(surface, new Point(0, 0), new Point(10, 10));
        CollectionAssert.AreEqual(new[] { device.Leds[0] }, group.Leds);

        device.Location = new Point(-10, 0);
        CollectionAssert.AreEqual(new[] { device.Leds[1] }, group.Leds);
    }

    [TestMethod]
    public void RectangleLedGroupFromLedsUsesAbsolutePositions()
    {
        (RGBSurface surface, TestDevice device) = CreateSurface();
        device.Location = new Point(100, 0);

        RectangleLedGroup group = new(surface, device.Leds[0], device.Leds[1]);

        CollectionAssert.AreEqual(new[] { device.Leds[0], device.Leds[1] }, group.Leds);
    }

    [TestMethod]
    public void RectangleLedGroupIsEmptyWhileDetached()
    {
        RectangleLedGroup group = new(null, new Rectangle(0, 0, 100, 100));

        Assert.IsEmpty(group.Leds);
    }

    [TestMethod]
    public void ToListLedGroupKeepsSurfaceAndSettings()
    {
        (RGBSurface surface, TestDevice device) = CreateSurface();
        SolidColorBrush brush = new(RED);
        RectangleLedGroup group = new(surface, new Rectangle(0, 0, 20, 10))
        {
            Brush = brush,
            ZIndex = 3,
            BlendMode = BlendMode.Screen,
            Opacity = 0.5f,
            IsEnabled = false
        };

        ListLedGroup list = group.ToListLedGroup();

        Assert.IsNull(group.Surface);
        Assert.AreSame(surface, list.Surface);
        CollectionAssert.AreEqual(new[] { device.Leds[0], device.Leds[1] }, list.Leds);
        Assert.AreSame(brush, list.Brush);
        Assert.AreEqual(3, list.ZIndex);
        Assert.AreEqual(BlendMode.Screen, list.BlendMode);
        Assert.AreEqual(0.5f, list.Opacity);
        Assert.IsFalse(list.IsEnabled);
        Assert.HasCount(1, surface.Renderers);
    }

    [TestMethod]
    public void ToListLedGroupReturnsListLedGroupsAsTheyAre()
    {
        ListLedGroup group = new();
        Assert.AreSame(group, group.ToListLedGroup());
    }

    [TestMethod]
    public void ExcludeRemovesLeds()
    {
        (RGBSurface surface, TestDevice device) = CreateSurface();
        SurfaceLedGroup group = new(surface);

        ListLedGroup list = group.Exclude(device.Leds[1]);

        CollectionAssert.AreEqual(new[] { device.Leds[0], device.Leds[2] }, list.Leds);
        Assert.AreSame(surface, list.Surface);
    }
}
