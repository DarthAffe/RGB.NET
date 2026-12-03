using System;
using System.Threading.Tasks;
using HPPH;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Rendering;
using static RGB.NET.Integration.Tests.Pipeline;

namespace RGB.NET.Integration.Tests;

[TestClass]
public class RenderingTest
{
    #region Constants

    private static readonly ColorBGRA BLACK_BGRA = new(0, 0, 0, 255);

    #endregion

    #region Helper

    // only the group draws
    private static async Task<(DeviceId Id, SurfaceLedGroup Group)> StartAsync(Pipeline pipeline, IBrush brush)
    {
        pipeline.Surface.RemoveRenderer(pipeline.Renderer);
        DeviceId id = pipeline.Provider.SimulateArrive(Layouts.Keyboard(), "keyboard");
        await pipeline.StartAsync();

        SurfaceLedGroup group = new(pipeline.Surface) { Brush = brush };
        return (id, group);
    }

    #endregion

    #region Tests

    [TestMethod]
    public async Task FlashPauseTurnsTheLedsOff()
    {
        SolidColorBrush brush = new(RED);
        brush.AddDecorator(new FlashDecorator { Attack = 0, Decay = 0, Sustain = 0.5f, Release = 0, Interval = 0.5f });
        await using Pipeline pipeline = new();
        (DeviceId id, _) = await StartAsync(pipeline, brush);

        pipeline.Surface.Update();
        await pipeline.WaitForWritesAsync(id, 3);

        pipeline.Time.Advance(TimeSpan.FromSeconds(0.5));
        pipeline.Surface.Update();
        await pipeline.WaitForWritesAsync(id, 6);

        CollectionAssert.AreEqual(All(3, RED_BGRA), pipeline.Write(id, 1));
        CollectionAssert.AreEqual(All(3, BLACK_BGRA), pipeline.Write(id, 2));
    }

    [TestMethod]
    public async Task HiddenGroupsTurnTheirLedsOff()
    {
        await using Pipeline pipeline = new();
        (DeviceId id, SurfaceLedGroup group) = await StartAsync(pipeline, new SolidColorBrush(RED));

        pipeline.Surface.Update();
        await pipeline.WaitForWritesAsync(id, 3);

        group.Opacity = 0;
        pipeline.Surface.Update();
        await pipeline.WaitForWritesAsync(id, 6);

        group.Opacity = 1;
        pipeline.Surface.Update();
        await pipeline.WaitForWritesAsync(id, 9);

        group.IsEnabled = false;
        pipeline.Surface.Update();
        await pipeline.WaitForWritesAsync(id, 12);

        CollectionAssert.AreEqual(All(3, BLACK_BGRA), pipeline.Write(id, 2));
        CollectionAssert.AreEqual(All(3, RED_BGRA), pipeline.Write(id, 3));
        CollectionAssert.AreEqual(All(3, BLACK_BGRA), pipeline.Write(id, 4));
    }

    #endregion
}
