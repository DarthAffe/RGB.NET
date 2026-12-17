using System.Collections.Concurrent;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using static RGB.NET.Integration.Tests.Pipeline;

namespace RGB.NET.Integration.Tests;

[TestClass]
public class MetricsTest
{
    #region Tests

    [TestMethod]
    public async Task WritesFailuresAndConnectionChangesAreReported()
    {
        using TestMeterListener listener = new();
        await using Pipeline pipeline = new();
        DeviceId id = pipeline.Provider.SimulateArrive(Layouts.Keyboard(), "metrics");
        await pipeline.StartAsync();
        ConcurrentQueue<DeviceConnectionChangedEventArgs> changes = RecordChanges(pipeline.Device(id));
        string device = id.ToString();

        // Three failures disconnect the device, the fresh snapshot rebinds it and the frame is sent again
        pipeline.Provider.FailNextWrites(id, 3);
        pipeline.Render(RED);
        await pipeline.AdvanceUntilAsync(() => (changes.Count == 2) && (listener.Tagged("rgbnet.device.writes", "device", device).Length == 4));

        Assert.IsTrue(listener.Tagged("rgbnet.device.writes", "device", device).All(x => Equals(x.Tags["provider"], "Debug")));
        CollectionAssert.AreEqual(new[] { "Retry", "Retry", "Retry" }, listener.Tagged("rgbnet.device.write.failures", "device", device).Select(x => x.Tags["result"]).ToArray());
        CollectionAssert.AreEqual(new[] { "WriteFailures", "Rebound" }, listener.Tagged("rgbnet.device.connection.changes", "device", device).Select(x => x.Tags["reason"]).ToArray());
        Assert.AreEqual(4 * 3, listener.Tagged("rgbnet.device.leds.sent", "device", device).Sum(x => x.Value));
        Assert.HasCount(4, listener.Tagged("rgbnet.device.write.duration", "device", device));
        Assert.IsTrue(listener.Tagged("rgbnet.device.write.duration", "device", device).All(x => Equals(x.Tags["provider"], "Debug")));
    }

    #endregion
}
