using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.PicoPi;
using RGB.NET.Devices.PicoPi.Protocol;
using RGB.NET.HID;

namespace RGB.NET.Devices.Tests.PicoPi;

[TestClass]
public class PicoPiDeviceProviderTest
{
    #region Constants

    private const string PATH = @"\\?\hid#vid_1209&pid_2812#pico";
    private const string ID = "E6605838833A2B2F";
    private const int OUTDATED_FIRMWARE = 13000;
    private const int TOO_MANY_LEDS = 13002;

    private static readonly byte[] ID_BYTES = Convert.FromHexString(ID);
    private static readonly TimeSpan DEBOUNCE = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan WAIT_TIMEOUT = TimeSpan.FromSeconds(10);

    #endregion

    #region Helper

    private static HidDeviceDefinition<object> Definition
    {
        get
        {
            Assert.IsTrue(PicoPiDeviceDefinitions.Default.TryGet(PicoPiDeviceDefinitions.VENDOR_ID, PicoPiDeviceDefinitions.HID_BULK_CONTROLLER_PID, out HidDeviceDefinition<object> definition));
            return definition;
        }
    }

    private static PicoPiConnection Connection(string id, params (int ledCount, int pin)[] channels)
        => new(new TestHidDevice(PicoPiDeviceDefinitions.VENDOR_ID, PicoPiDeviceDefinitions.HID_BULK_CONTROLLER_PID),
               new FirmwareIdentity(2, 0x0200, id, 2048, [.. channels.Select(x => new FirmwareChannel(x.ledCount, x.pin))]),
               new PicoPiBoard(1), UpdateMode.Hid, NullLogger.Instance, "PicoPi");

    private static PicoPiDeviceDescriptor Descriptor(string id, int channel, int ledCount, int pin = 2)
        => new("PicoPi", Definition, Connection(id, (ledCount, pin)), channel, ledCount, pin);

    private static PicoPiDeviceProviderOptions Options(FakeTimeProvider time)
        => new()
           {
               UpdateMode = UpdateMode.Hid,
               TimeProvider = time,
               Watch = { Debounce = TimeSpan.Zero },
               SessionRetry = { Enabled = false }
           };

    // The fake time is moved on while waiting to let the debounces of the watcher pass
    private static async Task WaitUntilAsync(Func<bool> condition, FakeTimeProvider time, TimeSpan step)
    {
        DateTime end = DateTime.UtcNow + WAIT_TIMEOUT;
        while (!condition())
        {
            if (DateTime.UtcNow > end) throw new AssertFailedException("The condition was not met in time.");

            time.Advance(step);
            await Task.Delay(10);
        }
    }

    private static Color Rgb(float r, float g, float b) => new(1, r, g, b);

    private static void SetColors(RGBSurface surface, IRGBDevice device, Color color)
    {
        device.Submit([.. Enumerable.Repeat(color, device.Leds.Count)]);
        surface.Update();
    }

    private static bool LastShowIs(TestPico pico, params byte[][] channels)
    {
        byte[][][] shows = pico.Shows;
        return (shows.Length > 0) && shows[^1].Zip(channels).All(x => x.First.SequenceEqual(x.Second));
    }

    #endregion

    #region Tests

    [TestMethod]
    public void EveryChannelHasItsOwnId()
    {
        Assert.AreEqual(new DeviceId("PicoPi", "E6605838833A2B2F:1"), Descriptor("E6605838833A2B2F", 1, 50).Id);
        Assert.AreEqual(Descriptor("A", 1, 50).Id, Descriptor("A", 1, 20).Id);

        Assert.AreNotEqual(Descriptor("A", 1, 50).Id, Descriptor("A", 2, 50).Id);
        Assert.AreNotEqual(Descriptor("A", 1, 50).Id, Descriptor("B", 1, 50).Id);
    }

    [TestMethod]
    public void AnotherLedCountHasAnotherSignature()
    {
        Assert.AreEqual(Descriptor("A", 1, 50).LedSignature, Descriptor("B", 2, 50).LedSignature);
        Assert.AreNotEqual(Descriptor("A", 1, 50).LedSignature, Descriptor("A", 1, 20).LedSignature);
    }

    [TestMethod]
    public void TheDeviceInfoTellsTheChannel()
    {
        PicoPiRGBDeviceInfo info = new(Descriptor("E6605838833A2B2F", 2, 30, 7), "RGB.NET WS2812B-Controller");

        Assert.AreEqual(RGBDeviceType.LedStripe, info.DeviceType);
        Assert.AreEqual("RGB.NET", info.Manufacturer);
        Assert.AreEqual("WS2812B-Controller", info.Model);
        Assert.AreEqual(new UsbId(0x1209, 0x2812), info.UsbId);
        Assert.AreEqual("RGB.NET WS2812B-Controller", info.DeviceName);
        Assert.AreEqual("E6605838833A2B2F", info.Id);
        Assert.AreEqual((0x0200, 2, 30, 7), (info.Version, info.Channel, info.LedCount, info.Pin));
    }

    [TestMethod]
    public void TheStripeMappingCoversTheLongestChannel()
    {
        Assert.IsTrue(LedMappings.StripeMapping.IsFrozen);
        Assert.AreEqual(2048, LedMappings.MAX_LEDS_PER_CHANNEL);
        Assert.AreEqual(LedMappings.MAX_LEDS_PER_CHANNEL, LedMappings.StripeMapping.Count);

        CollectionAssert.AreEqual(Enumerable.Range(0, 3).Select(x => LedId.LedStripe1 + x).ToArray(), PicoPiDeviceDescriptor.GetLedIds(3).ToArray());
        Assert.AreEqual(LedId.LedStripe2048, PicoPiDeviceDescriptor.GetLedIds(LedMappings.MAX_LEDS_PER_CHANNEL).Last());

        // LEDs after the stripe ids stay black
        Assert.AreEqual(LedMappings.MAX_LEDS_PER_CHANNEL, PicoPiDeviceDescriptor.GetLedIds(LedMappings.MAX_LEDS_PER_CHANNEL + 10).Count());
    }

    [TestMethod]
    public void OnlyTheLastConnectionTurnsTheLedsOff()
    {
        PicoPiBoard board = new(1);
        PicoPiConnection first = Connection("A");
        PicoPiConnection second = Connection("A");

        board.OnOpened(first);
        board.OnOpened(second);

        Assert.IsFalse(board.OnClosed(first));
        Assert.IsTrue(board.OnClosed(second));
    }

    [TestMethod]
    public async Task TheChannelsOfAPicoAreLoaded()
    {
        using TestHidDeviceList devices = new();
        using TestPico pico = new(PATH, ID_BYTES, (3, 2), (0, 3), (2, 7));
        devices.Add(pico);
        await using PicoPiDeviceProvider provider = new(Options(new FakeTimeProvider()));

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        IRGBDevice[] loaded = [.. result.Devices.OrderBy(x => ((PicoPiRGBDeviceInfo)x.DeviceInfo).Channel)];

        // Numbered from 1 like v1 to keep the ids
        CollectionAssert.AreEqual(new[] { $"PicoPi:{ID}:1", $"PicoPi:{ID}:3" }, loaded.Select(x => x.Id.ToString()).ToArray());
        CollectionAssert.AreEqual(new[] { 3, 2 }, loaded.Select(x => x.Leds.Count).ToArray());

        PicoPiRGBDeviceInfo info = (PicoPiRGBDeviceInfo)loaded[1].DeviceInfo;
        Assert.AreEqual(ID, info.Id);
        Assert.AreEqual((FakeFirmware.FIRMWARE_VERSION, 3, 2, 7), (info.Version, info.Channel, info.LedCount, info.Pin));

        await provider.StopAsync();
        Assert.AreEqual(0, pico.OpenStreams);
    }

    [TestMethod]
    public async Task TheChannelsAreShownTogether()
    {
        using TestHidDeviceList devices = new();
        using TestPico pico = new(PATH, ID_BYTES, (3, 2), (2, 3));
        devices.Add(pico);
        FakeTimeProvider time = new();
        await using PicoPiDeviceProvider provider = new(Options(time));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);

        IRGBDevice[] loaded = [.. provider.Devices.OrderBy(x => ((PicoPiRGBDeviceInfo)x.DeviceInfo).Channel)];
        loaded[0].Submit([Rgb(1, 0, 0), Rgb(0, 1, 0), Rgb(0, 0, 1)]);
        loaded[1].Submit([Rgb(1, 1, 1), Rgb(1, 0, 1)]);
        surface.Update();

        await WaitUntilAsync(() => LastShowIs(pico, [255, 0, 0, 0, 255, 0, 0, 0, 255], [255, 255, 255, 255, 0, 255]), time, TimeSpan.Zero);

        // Both channels in one show
        Assert.IsTrue(pico.Shows.Any(x => x[0].Any(c => c != 0) && x[1].Any(c => c != 0)));
    }

    [TestMethod]
    public async Task ABrokenFrameIsSentAgain()
    {
        using TestHidDeviceList devices = new();
        using TestPico pico = new(PATH, ID_BYTES, (2, 2));
        devices.Add(pico);
        FakeTimeProvider time = new();
        await using PicoPiDeviceProvider provider = new(Options(time));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);

        IRGBDevice device = provider.Devices.Single();
        pico.BreaksNextSet = true;
        SetColors(surface, device, Rgb(0, 1, 0));

        await WaitUntilAsync(() => LastShowIs(pico, [0, 255, 0, 0, 255, 0]), time, TimeSpan.FromSeconds(1));

        // The broken one was shown with the wrong color first
        Assert.IsFalse(pico.BreaksNextSet);
        Assert.IsGreaterThanOrEqualTo(2, pico.Shows.Length);
        Assert.AreEqual(DeviceConnectionState.Connected, device.ConnectionState);
    }

    [TestMethod]
    public async Task TheLedsAreTurnedOffWhenTheProviderStops()
    {
        using TestHidDeviceList devices = new();
        using TestPico pico = new(PATH, ID_BYTES, (2, 2), (1, 3));
        devices.Add(pico);
        FakeTimeProvider time = new();
        await using PicoPiDeviceProvider provider = new(Options(time));
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);

        foreach (IRGBDevice device in provider.Devices)
            device.Submit([.. Enumerable.Repeat(Rgb(1, 1, 1), device.Leds.Count)]);
        surface.Update();
        await WaitUntilAsync(() => LastShowIs(pico, [255, 255, 255, 255, 255, 255], [255, 255, 255]), time, TimeSpan.Zero);

        await provider.StopAsync();

        Assert.IsTrue(LastShowIs(pico, [0, 0, 0, 0, 0, 0], [0, 0, 0]));
        Assert.AreEqual(0, pico.OpenStreams);
    }

    [TestMethod]
    public async Task AnOutdatedFirmwareIsReportedOnce()
    {
        using TestHidDeviceList devices = new();
        TestV1Pico pico = new(PATH);
        devices.Add(pico);
        TestLogger logger = new();
        FakeTimeProvider time = new();
        await using PicoPiDeviceProvider provider = new(Options(time), logger);

        ProviderStartResult result = await provider.StartAsync();
        Assert.AreEqual(ProviderState.Ready, result.State);
        Assert.IsEmpty(result.Devices);

        // It is described again when it is plugged in again
        int enumerations = devices.Enumerations;
        devices.Remove(pico);
        await WaitUntilAsync(() => devices.Enumerations > enumerations, time, DEBOUNCE);
        devices.Add(pico);
        await WaitUntilAsync(() => pico.OpenCount >= 2, time, DEBOUNCE);

        Assert.IsEmpty(provider.Devices);
        Assert.AreEqual(1, logger.Count(OUTDATED_FIRMWARE));
        Assert.AreEqual(0, pico.OpenStreams);
    }

    [TestMethod]
    public async Task ChannelsAreCappedAtTheLedIds()
    {
        using TestHidDeviceList devices = new();
        using TestPico pico = new(PATH, ID_BYTES, (2100, 2), (3, 3));
        devices.Add(pico);
        TestLogger logger = new();
        FakeTimeProvider time = new();
        await using PicoPiDeviceProvider provider = new(Options(time), logger);
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);

        IRGBDevice[] loaded = [.. provider.Devices.OrderBy(x => ((PicoPiRGBDeviceInfo)x.DeviceInfo).Channel)];
        Assert.AreEqual(LedMappings.MAX_LEDS_PER_CHANNEL, ((PicoPiRGBDeviceInfo)loaded[0].DeviceInfo).LedCount);
        Assert.AreEqual(1, logger.Count(TOO_MANY_LEDS));

        // The LEDs after the ids stay black
        loaded[0].Submit([.. Enumerable.Repeat(Rgb(1, 0, 0), loaded[0].Leds.Count)]);
        loaded[1].Submit([Rgb(0, 0, 1), Rgb(0, 0, 1), Rgb(0, 0, 1)]);
        surface.Update();

        byte[] red = [.. Enumerable.Repeat<byte[]>([255, 0, 0], LedMappings.MAX_LEDS_PER_CHANNEL).SelectMany(x => x), .. new byte[(2100 - LedMappings.MAX_LEDS_PER_CHANNEL) * 3]];
        await WaitUntilAsync(() => LastShowIs(pico, red, [0, 0, 255, 0, 0, 255, 0, 0, 255]), time, TimeSpan.Zero);
    }

    [TestMethod]
    public void TheOptionsAreValid()
    {
        using PicoPiDeviceProvider provider = new();

        Assert.AreEqual("PicoPi", provider.Name);
        Assert.AreEqual(ProviderState.Stopped, provider.State);
    }

    [TestMethod]
    public void TheDefaultsAreTheKnownDevices()
    {
        PicoPiDeviceProviderOptions options = new();

        Assert.AreSame(PicoPiDeviceDefinitions.Default, options.DeviceDefinitions);
        Assert.AreEqual(UpdateMode.Auto, options.UpdateMode);
    }

    [TestMethod]
    public void DefinitionsAreRequired()
        => Assert.ThrowsExactly<ArgumentException>(() => new PicoPiDeviceProvider(new PicoPiDeviceProviderOptions { DeviceDefinitions = null! }));

    [TestMethod]
    public void TheUpdateModeHasToBeKnown()
        => Assert.ThrowsExactly<ArgumentException>(() => new PicoPiDeviceProvider(new PicoPiDeviceProviderOptions { UpdateMode = (UpdateMode)42 }));

    #endregion
}
