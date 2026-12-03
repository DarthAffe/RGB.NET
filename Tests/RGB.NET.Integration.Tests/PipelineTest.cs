using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using static RGB.NET.Integration.Tests.Pipeline;

namespace RGB.NET.Integration.Tests;

[TestClass]
public class PipelineTest
{
    #region Tests

    [TestMethod]
    public async Task FramesAreWrittenToTheDevices()
    {
        await using Pipeline pipeline = new();
        DeviceId keyboard = pipeline.Provider.SimulateArrive(Layouts.Keyboard(), "keyboard");
        DeviceId mouse = pipeline.Provider.SimulateArrive(Layouts.Mouse(), "mouse");
        await pipeline.StartAsync();

        pipeline.Render(RED);
        await pipeline.WaitForWritesAsync(keyboard, 3);
        await pipeline.WaitForWritesAsync(mouse, 1);

        CollectionAssert.AreEqual(All(3, RED_BGRA), pipeline.Write(keyboard, 1));
        CollectionAssert.AreEqual(All(1, RED_BGRA), pipeline.Write(mouse, 1));
    }

    [TestMethod]
    public async Task FlushSendsEveryLedAgain()
    {
        await using Pipeline pipeline = new();
        DeviceId id = pipeline.Provider.SimulateArrive(Layouts.Keyboard(), "keyboard");
        await pipeline.StartAsync();
        pipeline.Render(RED);
        await pipeline.WaitForWritesAsync(id, 3);

        pipeline.Surface.Update(UpdateFlags.FlushLeds);
        await pipeline.WaitForWritesAsync(id, 6);

        CollectionAssert.AreEqual(All(3, RED_BGRA), pipeline.Write(id, 2));
    }

    [TestMethod]
    public async Task UnchangedOutputIsNotWritten()
    {
        await using Pipeline pipeline = new();
        DeviceId id = pipeline.Provider.SimulateArrive(Layouts.Keyboard(), "keyboard");
        await pipeline.StartAsync();
        pipeline.Render(RED);
        await pipeline.WaitForWritesAsync(id, 3);

        for (int i = 0; i < 5; i++)
            pipeline.Surface.Update();

        // rounds to the same 8-bit color
        pipeline.Render(new Color(1, 1, 0.001f, 0));

        // the next change is the second write, so nothing was written in between
        pipeline.Render(RED, BLUE, RED);
        await pipeline.WaitForWritesAsync(id, 4);

        CollectionAssert.AreEqual(new[] { (1, BLUE_BGRA) }, pipeline.Write(id, 2));
        Assert.HasCount(4, pipeline.Provider.GetWrites(id));
        Assert.IsTrue(pipeline.Provider.GetWrites(id).All(x => x.WriteNumber <= 2));
    }

    #endregion
}
