using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;

namespace RGB.NET.Rendering.Tests.Groups;

[TestClass]
public class LedGroupRendererTest
{
    private static readonly Color RED = new(1f, 1, 0, 0);
    private static readonly Color BLUE = new(1f, 0, 0, 1);

    private static (RGBSurface surface, TestDevice device) CreateSurface(int ledCount = 3, bool clearAfterCommit = false)
    {
        RGBSurface surface = new(new SurfaceOptions { ClearAfterCommit = clearAfterCommit });
        TestDevice device = TestDevice.CreateRow(ledCount);
        surface.Attach(device);
        return (surface, device);
    }

    private static void Render(RGBSurface surface) => surface.Update(UpdateFlags.SkipCommit);

    [TestMethod]
    public void GroupDrawsOnlyItsLeds()
    {
        (RGBSurface surface, TestDevice device) = CreateSurface();
        _ = new ListLedGroup(surface, [device.Leds[0], device.Leds[2]]) { Brush = new SolidColorBrush(RED) };

        Render(surface);

        Assert.AreEqual(RED, device.Leds[0].Color);
        Assert.AreEqual(Color.Transparent, device.Leds[1].Color);
        Assert.AreEqual(RED, device.Leds[2].Color);
    }

    [TestMethod]
    public void GroupsShareOneRendererPerSurface()
    {
        (RGBSurface surface, TestDevice device) = CreateSurface();
        _ = new ListLedGroup(surface, device.Leds);
        _ = new SurfaceLedGroup(surface);

        Assert.HasCount(1, surface.Renderers);
        Assert.IsInstanceOfType<LedGroupRenderer>(surface.Renderers[0]);
    }

    [TestMethod]
    public void HigherZIndexIsDrawnOnTop()
    {
        (RGBSurface surface, TestDevice device) = CreateSurface();
        ListLedGroup top = new(surface, device.Leds) { Brush = new SolidColorBrush(RED), ZIndex = 1 };
        _ = new ListLedGroup(surface, device.Leds) { Brush = new SolidColorBrush(BLUE) };

        Render(surface);
        Assert.AreEqual(RED, device.Leds[0].Color);

        top.ZIndex = -1;
        Render(surface);
        Assert.AreEqual(BLUE, device.Leds[0].Color);
    }

    [TestMethod]
    public void EqualZIndexIsDrawnInAttachOrder()
    {
        (RGBSurface surface, TestDevice device) = CreateSurface();
        _ = new ListLedGroup(surface, device.Leds) { Brush = new SolidColorBrush(RED) };
        _ = new ListLedGroup(surface, device.Leds) { Brush = new SolidColorBrush(BLUE) };

        Render(surface);

        Assert.AreEqual(BLUE, device.Leds[0].Color);
    }

    [TestMethod]
    [DataRow(new[] { 0, 1, 2, 3 })]
    [DataRow(new[] { 1, 2 })]
    [DataRow(new[] { 3, 1, 0, 2 })]
    [DataRow(new[] { 0, 2, 3 })]
    public void ColorsReachTheirLedsInAnyOrder(int[] ledIndices)
    {
        (RGBSurface surface, TestDevice device) = CreateSurface(4);
        Led[] leds = [.. ledIndices.Select(x => device.Leds[x])];

        // The color at an offset is (1, offset, 0, 0), absolute mode puts the offset at the position on the surface
        LinearGradient gradient = new(new GradientStop(0, new Color(1f, 0, 0, 0)), new GradientStop(1, new Color(1f, 1, 0, 0)));
        _ = new ListLedGroup(surface, leds) { Brush = new TextureBrush(new LinearGradientTexture(gradient)) { Mode = RenderMode.Absolute } };

        Render(surface);

        for (int i = 0; i < 4; i++)
        {
            if (ledIndices.Contains(i))
                ColorAssert.AreClose(new Color(1, (i + 0.5f) / 4, 0, 0), device.Leds[i].Color, 1E-5f);
            else
                Assert.AreEqual(Color.Transparent, device.Leds[i].Color);
        }
    }

    [TestMethod]
    public void BlendModeMixesWithLowerGroups()
    {
        (RGBSurface surface, TestDevice device) = CreateSurface(clearAfterCommit: true);
        _ = new ListLedGroup(surface, device.Leds) { Brush = new SolidColorBrush(new Color(1, 0.5f, 0, 0)) };
        _ = new ListLedGroup(surface, device.Leds) { Brush = new SolidColorBrush(new Color(1, 0.25f, 0.5f, 0)), BlendMode = BlendMode.Add, ZIndex = 1 };

        Render(surface);

        ColorAssert.AreClose(new Color(1, 0.75f, 0.5f, 0), device.Leds[0].Color);
    }

    [TestMethod]
    public void GroupOpacityIsApplied()
    {
        (RGBSurface surface, TestDevice device) = CreateSurface(clearAfterCommit: true);
        _ = new ListLedGroup(surface, device.Leds) { Brush = new SolidColorBrush(RED) { Opacity = 0.5f }, Opacity = 0.5f };

        Render(surface);

        ColorAssert.AreClose(new Color(0.25f, 1, 0, 0), device.Leds[0].Color);
    }

    [TestMethod]
    public void DisabledGroupsAndBrushesAreSkipped()
    {
        (RGBSurface surface, TestDevice device) = CreateSurface();
        RecordingBrush disabledGroupBrush = new(RED);
        _ = new ListLedGroup(surface, [device.Leds[0]]) { Brush = disabledGroupBrush, IsEnabled = false };
        _ = new ListLedGroup(surface, [device.Leds[1]]) { Brush = new SolidColorBrush(RED) { IsEnabled = false } };
        _ = new ListLedGroup(surface, [device.Leds[2]]);

        Render(surface);

        foreach (Led led in device.Leds)
            Assert.AreEqual(Color.Transparent, led.Color);
        Assert.AreEqual(0, disabledGroupBrush.AdvanceCount);
    }

    [TestMethod]
    public void DetachedGroupIsNotDrawn()
    {
        (RGBSurface surface, TestDevice device) = CreateSurface();
        ListLedGroup group = new(surface, device.Leds) { Brush = new SolidColorBrush(RED) };

        Assert.IsTrue(group.Detach());
        Assert.IsFalse(group.Detach());
        Assert.IsNull(group.Surface);
        Render(surface);

        Assert.AreEqual(Color.Transparent, device.Leds[0].Color);
    }

    [TestMethod]
    public void AttachingToAnotherSurfaceThrows()
    {
        (RGBSurface surface, TestDevice device) = CreateSurface();
        ListLedGroup group = new(surface, device.Leds);

        group.Attach(surface);
        Assert.ThrowsExactly<InvalidOperationException>(() => group.Attach(new RGBSurface()));
        Assert.AreSame(surface, group.Surface);
    }

    [TestMethod]
    public void AttachingAfterTheSurfaceIsDisposedMovesTheGroup()
    {
        (RGBSurface surface, _) = CreateSurface();
        (RGBSurface other, TestDevice device) = CreateSurface();
        ListLedGroup group = new(surface, device.Leds) { Brush = new SolidColorBrush(RED) };

        surface.Dispose();
        group.Attach(other);
        Render(other);

        Assert.AreSame(other, group.Surface);
        Assert.AreEqual(RED, device.Leds[0].Color);
    }

    [TestMethod]
    public void AttachingAfterTheRendererIsRemovedAddsItAgain()
    {
        (RGBSurface surface, TestDevice device) = CreateSurface();
        ListLedGroup group = new(surface, device.Leds) { Brush = new SolidColorBrush(RED) };

        surface.RemoveRenderer(surface.Renderers[0]);
        group.Attach(surface);
        Render(surface);

        Assert.HasCount(1, surface.Renderers);
        Assert.AreEqual(RED, device.Leds[0].Color);
    }

    [TestMethod]
    public void AttachingToADisposedSurfaceKeepsTheGroup()
    {
        (RGBSurface surface, TestDevice device) = CreateSurface();
        ListLedGroup group = new(surface, device.Leds);
        RGBSurface disposed = new();
        surface.Dispose();
        disposed.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => group.Attach(disposed));
        Assert.AreSame(surface, group.Surface);
    }

    [TestMethod]
    public void NormalizedRectanglesArePassedToTheBrush()
    {
        (RGBSurface surface, TestDevice device) = CreateSurface();
        device.Location = new Point(100, 50);
        RecordingBrush brush = new(RED);
        _ = new ListLedGroup(surface, [device.Leds[1], device.Leds[2]]) { Brush = brush };

        Render(surface);
        CollectionAssert.AreEqual(new[] { new Rectangle(0, 0, 0.5f, 1), new Rectangle(0.5f, 0, 0.5f, 1) }, brush.NormalizedRectangles);

        brush.Mode = RenderMode.Absolute;
        Render(surface);
        CollectionAssert.AreEqual(new[] { new Rectangle(1 / 3.0f, 0, 1 / 3.0f, 1), new Rectangle(2 / 3.0f, 0, 1 / 3.0f, 1) }, brush.NormalizedRectangles);
    }

    [TestMethod]
    [DataRow(RenderMode.Relative)]
    [DataRow(RenderMode.Absolute)]
    public void LedsWithoutHeightAreNormalizedToTheWholeHeight(RenderMode mode)
    {
        RGBSurface surface = new();
        TestDevice device = TestDevice.CreateRow(3, ledHeight: 0);
        surface.Attach(device);
        RecordingBrush brush = new(RED) { Mode = mode };
        ListLedGroup group = new(surface, device.Leds) { Brush = brush };

        Render(surface);
        CollectionAssert.AreEqual(new[] { new Rectangle(0, 0, 1 / 3.0f, 1), new Rectangle(1 / 3.0f, 0, 1 / 3.0f, 1), new Rectangle(2 / 3.0f, 0, 1 / 3.0f, 1) }, brush.NormalizedRectangles);

        NoiseTexture texture = new(new LinearGradient(new GradientStop(0, RED), new GradientStop(1, BLUE)), new PerlinNoise());
        group.Brush = new TextureBrush(texture) { Mode = mode };
        Render(surface);
        for (int i = 0; i < 3; i++)
        {
            Assert.AreEqual(texture.Sample(new Rectangle(i / 3.0f, 0, 1 / 3.0f, 1)), device.Leds[i].Color);
            Assert.IsFalse(float.IsNaN(device.Leds[i].Color.R), $"LED {i}");
        }
    }

    [TestMethod]
    public void RelativeModeRendersInGroupBounds()
    {
        (RGBSurface surface, TestDevice device) = CreateSurface();
        device.Location = new Point(100, 50);
        RecordingBrush brush = new(RED);
        _ = new ListLedGroup(surface, [device.Leds[1], device.Leds[2]]) { Brush = brush };

        Render(surface);

        Assert.AreEqual(new Rectangle(0, 0, 20, 10), brush.Area);
        Assert.AreEqual(new Rectangle(0, 0, 10, 10), brush.Targets[0].Rectangle);
        Assert.AreEqual(new Rectangle(10, 0, 10, 10), brush.Targets[1].Rectangle);
    }

    [TestMethod]
    public void AbsoluteModeRendersInSurfaceBounds()
    {
        (RGBSurface surface, TestDevice device) = CreateSurface();
        device.Location = new Point(100, 50);
        RecordingBrush brush = new(RED) { Mode = RenderMode.Absolute };
        _ = new ListLedGroup(surface, [device.Leds[1]]) { Brush = brush };

        Render(surface);

        Assert.AreEqual(surface.Boundary, brush.Area);
        Assert.AreEqual(device.Leds[1].AbsoluteBoundary, brush.Targets[0].Rectangle);
    }

    [TestMethod]
    public void TargetsFollowDeviceMoves()
    {
        (RGBSurface surface, TestDevice device) = CreateSurface();
        RecordingBrush brush = new(RED) { Mode = RenderMode.Absolute };
        _ = new ListLedGroup(surface, [device.Leds[0]]) { Brush = brush };

        Render(surface);
        device.Location = new Point(30, 40);
        Render(surface);

        Assert.AreEqual(new Rectangle(30, 40, 10, 10), brush.Targets[0].Rectangle);
    }

    [TestMethod]
    public void TargetsFollowModeChanges()
    {
        (RGBSurface surface, TestDevice device) = CreateSurface();
        device.Location = new Point(100, 0);
        RecordingBrush brush = new(RED);
        _ = new ListLedGroup(surface, [device.Leds[0]]) { Brush = brush };

        Render(surface);
        brush.Mode = RenderMode.Absolute;
        Render(surface);

        Assert.AreEqual(new Rectangle(100, 0, 10, 10), brush.Targets[0].Rectangle);
    }

    [TestMethod]
    public void TargetsFollowGroupChanges()
    {
        (RGBSurface surface, TestDevice device) = CreateSurface();
        ListLedGroup group = new(surface, [device.Leds[0]]) { Brush = new SolidColorBrush(RED) };

        Render(surface);
        group.Add(device.Leds[1]);
        Render(surface);

        Assert.AreEqual(RED, device.Leds[1].Color);
    }

    [TestMethod]
    public void TargetsFollowReconfiguredLeds()
    {
        (RGBSurface surface, TestDevice device) = CreateSurface();
        RecordingBrush brush = new(RED);
        _ = new ListLedGroup(surface, device.Leds) { Brush = brush };
        Led second = device.Leds[1];

        Render(surface);
        device.ConfigureLeds(leds => leds.Remove(LedId.Keyboard_Escape));
        Render(surface);

        Assert.HasCount(2, brush.Targets);
        Assert.AreEqual(0, second.Index);
        Assert.AreEqual(RED, second.Color);
    }

    [TestMethod]
    public void LedsOfDevicesOnOtherSurfacesAreSkipped()
    {
        (RGBSurface surface, TestDevice device) = CreateSurface();
        TestDevice other = TestDevice.CreateRow(1, "other");
        RecordingBrush brush = new(RED);
        _ = new ListLedGroup(surface, [device.Leds[0], other.Leds[0]]) { Brush = brush };

        Render(surface);

        Assert.HasCount(1, brush.Targets);
        Assert.AreEqual(Color.Transparent, other.Leds[0].Color);
    }

    [TestMethod]
    public void SharedBrushAdvancesOncePerFrame()
    {
        (RGBSurface surface, TestDevice device) = CreateSurface();
        RecordingBrush brush = new(RED);
        _ = new ListLedGroup(surface, [device.Leds[0]]) { Brush = brush };
        _ = new ListLedGroup(surface, [device.Leds[1]]) { Brush = brush };

        Render(surface);
        Render(surface);

        Assert.AreEqual(2, brush.AdvanceCount);
        Assert.AreEqual(RED, device.Leds[0].Color);
        Assert.AreEqual(RED, device.Leds[1].Color);
    }

    [TestMethod]
    public void FailingGroupDoesNotStopOtherGroups()
    {
        (RGBSurface surface, TestDevice device) = CreateSurface();
        RecordingBrush failing = new(BLUE) { Throw = true };
        ListLedGroup failed = new(surface, device.Leds) { Brush = failing, ZIndex = 2 };
        _ = new ListLedGroup(surface, device.Leds) { Brush = new RecordingBrush(BLUE) { Throw = true }, ZIndex = 3 };
        _ = new ListLedGroup(surface, device.Leds) { Brush = new SolidColorBrush(RED), ZIndex = 1 };
        List<Exception> exceptions = [];
        surface.RendererFailed += (_, args) => exceptions.Add(args.Exception);

        Render(surface);

        Assert.AreEqual(RED, device.Leds[0].Color);

        // The first failed group is named
        LedGroupRenderException exception = Assert.IsInstanceOfType<LedGroupRenderException>(exceptions.Single());
        Assert.AreSame(failed, exception.Group);
        Assert.AreSame(failing, exception.Brush);
        Assert.AreEqual(2, exception.FailedGroups);
        Assert.IsInstanceOfType<InvalidOperationException>(exception.InnerException);
        Assert.AreEqual("The ListLedGroup with z-index 2 failed to render the RecordingBrush: Test 1 more group(s) failed in the same frame.", exception.Message);
    }
}
