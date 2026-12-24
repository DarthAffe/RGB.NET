using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.Novation;
using RGB.NET.Devices.Novation.Native;

namespace RGB.NET.Devices.Tests.Novation;

[TestClass]
public class NovationDeviceProviderTest
{
    #region Constants

    private const string MK2_PATH = @"\\?\usb#vid_1235&pid_0069&mi_00#7&1&0&0000#{6994ad04-93ef-11d0-a3cc-00a0c9223196}\global";
    private const string PRO_PATH = @"\\?\usb#vid_1235&pid_0051&mi_00#7&2&0&0000#{6994ad04-93ef-11d0-a3cc-00a0c9223196}\global";

    // Names of Windows, the first port of the Pro is used by Ableton Live and the third is its MIDI jack
    private static readonly string[] PRO_PORTS = ["Launchpad Pro", "MIDIOUT2 (Launchpad Pro)", "MIDIOUT3 (Launchpad Pro)"];
    private static readonly string[] MINI_MK3_PORTS = ["LPMiniMK3 MIDI", "MIDIOUT2 (LPMiniMK3 MIDI)"];

    private const uint RESET_MESSAGE = 0xB0;

    private static readonly TimeSpan POLL_INTERVAL = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan WAIT_TIMEOUT = TimeSpan.FromSeconds(5);

    private static readonly Color RED = Color.FromRgb(255, 0, 0);
    private static readonly Color GREEN = Color.FromRgb(0, 255, 0);

    #endregion

    #region Helper

    private static NovationDeviceProvider Provider(TestMidiPorts ports, FakeTimeProvider time)
        => new(new NovationDeviceProviderOptions
               {
                   TimeProvider = time,
                   Watch = { PollInterval = POLL_INTERVAL, Debounce = TimeSpan.Zero },
                   SessionRetry = { Enabled = false }
               }, null, ports);

    // The fake time is moved on while waiting to let polls happen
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

    private static void SetColors(RGBSurface surface, IRGBDevice device, Color color, params (int index, Color color)[] others)
    {
        Color[] colors = [.. Enumerable.Repeat(color, device.Leds.Count)];
        foreach ((int index, Color other) in others)
            colors[index] = other;

        device.Submit(colors);
        surface.Update();
    }

    private static bool AllAre(TestMidiPort port, IRGBDevice device, byte velocity)
    {
        Dictionary<(byte status, byte number), byte> velocities = port.GetVelocities();
        return (velocities.Count == device.Leds.Count) && velocities.Values.All(x => x == velocity);
    }

    private static NovationDeviceDescriptor[] Describe(TestMidiPorts ports) => [.. NovationDeviceDescriptor.Describe("Novation", ports)];

    private static LaunchpadLayout[] Layouts => [LaunchpadIdMapping.LEGACY, LaunchpadIdMapping.MK2, LaunchpadIdMapping.MINI_MK3, LaunchpadIdMapping.PRO];

    #endregion

    #region Tests

    [TestMethod]
    public void EveryLedOfALayoutHasItsOwnKeyAndButton()
    {
        CollectionAssert.AreEqual(new[] { 80, 80, 80, 96 }, Layouts.Select(x => x.Leds.Length).ToArray());

        foreach (LaunchpadLayout layout in Layouts)
        {
            Assert.IsTrue(layout.Mapping.IsFrozen);
            Assert.AreEqual(layout.Leds.Length, layout.Mapping.Count);
            Assert.AreEqual(layout.Leds.Length, layout.Leds.Select(x => x.key.Index).Distinct().Count());
            Assert.AreEqual(layout.Leds.Length, layout.Leds.Select(x => (x.x, x.y)).Distinct().Count());
            Assert.AreEqual(LedSetSignature.From([.. layout.Leds.Select(x => x.id)]), layout.Signature);

            foreach ((LedId id, NovationLedKey key, int x, int y) in layout.Leds)
            {
                Assert.AreNotEqual(LedId.Invalid, id);
                Assert.IsTrue(key.Status is 0x90 or 0xB0, $"{id} has the status {key.Status}.");
                Assert.IsLessThan(128, (int)key.Number, $"{id} has the number {key.Number}.");
                Assert.IsTrue((x is >= 0 and <= 9) && (y is >= 0 and <= 9), $"{id} is at ({x}, {y}).");
            }
        }
    }

    [TestMethod]
    public void TheButtonsAroundTheGridOfTheProAreOnTheirSides()
    {
        Dictionary<LedId, (int x, int y)> positions = LaunchpadIdMapping.PRO.Leds.ToDictionary(x => x.id, x => (x.x, x.y));

        Assert.AreEqual((1, 1), positions[LedId.LedMatrix1]);
        Assert.AreEqual((8, 8), positions[LedId.LedMatrix64]);
        Assert.AreEqual((1, 0), positions[LedId.Custom1]); // Up
        Assert.AreEqual((9, 1), positions[LedId.Custom9]); // Scene1
        Assert.AreEqual((0, 1), positions[LedId.Custom17]); // Shift
        Assert.AreEqual((1, 9), positions[LedId.Custom25]); // Record Arm
        Assert.AreEqual((8, 9), positions[LedId.Custom32]); // Stop Clip
    }

    [TestMethod]
    public void TheRoundButtonsAreControlChanges()
    {
        // The square pads are notes
        foreach (LaunchpadLayout layout in new[] { LaunchpadIdMapping.MINI_MK3, LaunchpadIdMapping.PRO })
            foreach ((LedId id, NovationLedKey key, _, _) in layout.Leds)
                Assert.AreEqual(id is >= LedId.LedMatrix1 and <= LedId.LedMatrix64 ? 0x90 : 0xB0, key.Status, id.ToString());

        // The numbers of the programmer mode count the columns from the left and the rows from the bottom
        foreach ((LedId id, NovationLedKey key, int x, int y) in LaunchpadIdMapping.MINI_MK3.Leds)
            Assert.AreEqual(((9 - y) * 10) + x + 1, key.Number, id.ToString());

        foreach ((LedId id, NovationLedKey key, int x, int y) in LaunchpadIdMapping.PRO.Leds)
            Assert.AreEqual(((9 - y) * 10) + x, key.Number, id.ToString());
    }

    [TestMethod]
    [DataRow("Launchpad S", NovationDevices.LaunchpadS)]
    [DataRow("2- Launchpad S", NovationDevices.LaunchpadS)]
    [DataRow("Launchpad Mini", NovationDevices.LaunchpadMini)]
    [DataRow("Launchpad MK2", NovationDevices.LaunchpadMK2)]
    [DataRow("launchpad mk2", NovationDevices.LaunchpadMK2)]
    [DataRow("MIDIOUT2 (Launchpad Pro)", NovationDevices.LaunchpadPro)]
    [DataRow("MIDIOUT2 (2- Launchpad Pro)", NovationDevices.LaunchpadPro)]
    [DataRow("Launchpad Pro Standalone Port", NovationDevices.LaunchpadPro)]
    [DataRow("Launchpad Open", NovationDevices.LaunchpadCustomFirmware)]
    [DataRow("2- Launchpad Open", NovationDevices.LaunchpadCustomFirmware)]
    [DataRow("Launchpad Open Standalone Port", NovationDevices.LaunchpadCustomFirmware)]
    [DataRow("MIDIOUT2 (LPMiniMK3 MIDI)", NovationDevices.LaunchpadMiniMK3)]
    [DataRow("MIDIOUT2 (2- LPMiniMK3 MIDI)", NovationDevices.LaunchpadMiniMK3)]
    [DataRow("LPMiniMK3 MIDI In", NovationDevices.LaunchpadMiniMK3)]
    public void DevicesAreFoundByThePortName(string portName, NovationDevices expected)
        => Assert.AreEqual(expected, NovationDeviceDefinition.Find(portName)?.Device);

    [TestMethod]
    public void OtherPortsAreSkipped()
    {
        foreach (string portName in new[]
                                    {
                                        "", "Microsoft GS Wavetable Synth", "LPX MIDI", "Launchpad X",
                                        // The other ports of launchpads do not take the colors
                                        "Launchpad Pro", "2- Launchpad Pro", "MIDIOUT3 (Launchpad Pro)", "Launchpad Pro Live Port", "Launchpad Pro MIDI Port",
                                        "MIDIOUT2 (Launchpad Open)", "MIDIOUT3 (2- Launchpad Open)", "Launchpad Open MIDI Port",
                                        "LPMiniMK3 MIDI", "2- LPMiniMK3 MIDI", "LPMiniMK3 DAW In"
                                    })
            Assert.IsNull(NovationDeviceDefinition.Find(portName), portName);
    }

    [TestMethod]
    public void EveryDeviceHasADefinition()
    {
        CollectionAssert.AreEquivalent(Enum.GetValues<NovationDevices>(), NovationDeviceDefinition.DEFINITIONS.Select(x => x.Device).ToArray());

        Assert.AreEqual(NovationColorCapabilities.LimitedRG, NovationDeviceDefinition.Find("Launchpad S")!.ColorCapabilities);
        Assert.AreEqual(NovationColorCapabilities.RGB, NovationDeviceDefinition.Find("Launchpad MK2")!.ColorCapabilities);
        Assert.AreSame(LaunchpadIdMapping.LEGACY, NovationDeviceDefinition.Find("Launchpad Mini")!.Layout);
        Assert.AreSame(LaunchpadIdMapping.MK2, NovationDeviceDefinition.Find("Launchpad MK2")!.Layout);
        Assert.AreSame(LaunchpadIdMapping.MINI_MK3, NovationDeviceDefinition.Find(MINI_MK3_PORTS[1])!.Layout);
        Assert.AreSame(LaunchpadIdMapping.PRO, NovationDeviceDefinition.Find(PRO_PORTS[1])!.Layout);
        Assert.AreSame(LaunchpadIdMapping.PRO, NovationDeviceDefinition.Find("Launchpad Open")!.Layout);
    }

    [TestMethod]
    public void TheDeviceInterfaceIsTheKey()
    {
        TestMidiPorts ports = new();
        ports.Add("Microsoft GS Wavetable Synth");
        foreach (string port in PRO_PORTS)
            ports.Add(port, PRO_PATH);
        ports.Add("Launchpad MK2", MK2_PATH);

        NovationDeviceDescriptor[] descriptors = Describe(ports);

        CollectionAssert.AreEqual(new[] { $"path:{PRO_PATH}/0", $"path:{MK2_PATH}/0" }, descriptors.Select(x => x.Id.HardwareKey).ToArray());
        CollectionAssert.AreEqual(new[] { 2, 4 }, descriptors.Select(x => x.PortIndex).ToArray());
        CollectionAssert.AreEqual(new[] { "MIDIOUT2 (Launchpad Pro)", "Launchpad MK2" }, descriptors.Select(x => x.PortName).ToArray());
        Assert.IsTrue(descriptors.All(x => x.Id.Provider == "Novation"));

        NovationDeviceDescriptor descriptor = descriptors[1];
        Assert.AreEqual((RGBDeviceType.LedMatrix, "Novation", "Launchpad MK2"), (descriptor.DeviceType, descriptor.Manufacturer, descriptor.Model));
        Assert.AreEqual((NovationDevices.LaunchpadMK2, NovationColorCapabilities.RGB), (descriptor.NovationDevice, descriptor.ColorCapabilities));
        Assert.AreEqual(LaunchpadIdMapping.MK2.Signature, descriptor.LedSignature);
    }

    [TestMethod]
    public void WithoutADeviceInterfaceThePortNameIsTheKey()
    {
        TestMidiPorts ports = new();
        ports.Add("Launchpad S");
        ports.Add("2- Launchpad S");
        ports.Add("Launchpad S");

        CollectionAssert.AreEqual(new[] { "model:Launchpad S/0", "model:2- Launchpad S/0", "model:Launchpad S/1" }, Describe(ports).Select(x => x.Id.HardwareKey).ToArray());
        Assert.IsTrue(Describe(ports).All(x => x.Model == "Launchpad S"));
    }

    [TestMethod]
    public void ControlCharactersAreNoPartOfTheKey()
    {
        TestMidiPorts ports = new();
        ports.Add("Launchpad S");
        ports.Add("\u0001Launchpad S");

        CollectionAssert.AreEqual(new[] { "model:Launchpad S/0", "model:Launchpad S/1" }, Describe(ports).Select(x => x.Id.HardwareKey).ToArray());
    }

    [TestMethod]
    public void TheMessageContainsTheVelocity()
    {
        Assert.AreEqual(0x00055190u, new NovationLedKey(0x90, 81).CreateMessage(5));
        Assert.AreEqual(0x007F68B0u, new NovationLedKey(0xB0, 104).CreateMessage(127));
        Assert.AreEqual(81, new NovationLedKey(0x90, 81).Index);
        Assert.AreEqual(128 + 81, new NovationLedKey(0xB0, 81).Index);
    }

    [TestMethod]
    public void RgbColorsAreTheClosestColorOfThePalette()
    {
        Assert.AreEqual(0, RGBColorUpdateQueue.ConvertColor(Color.FromRgb(0, 0, 0)));
        Assert.AreEqual(3, RGBColorUpdateQueue.ConvertColor(Color.FromRgb(255, 255, 255)));
        Assert.AreEqual(5, RGBColorUpdateQueue.ConvertColor(RED));
        Assert.AreEqual(21, RGBColorUpdateQueue.ConvertColor(GREEN));
        Assert.AreEqual(45, RGBColorUpdateQueue.ConvertColor(Color.FromRgb(0, 0, 255)));

        foreach ((byte r, byte g, byte b, byte velocity) in RGBColorUpdateQueue.COLOR_PALETTE)
            Assert.AreEqual(velocity, RGBColorUpdateQueue.ConvertColor(Color.FromRgb(r, g, b)));
    }

    [TestMethod]
    public void RgbColorsMatchTheRedmeanDistance()
    {
        Color[] palette = [.. RGBColorUpdateQueue.COLOR_PALETTE.Select(x => Color.FromRgb(x.r, x.g, x.b))];

        for (int r = 0; r < 256; r += 15)
            for (int g = 0; g < 256; g += 15)
                for (int b = 0; b < 256; b += 15)
                {
                    Color color = Color.FromRgb((byte)r, (byte)g, (byte)b);

                    int best = 0;
                    for (int i = 1; i < palette.Length; i++)
                        if (palette[i].DistanceTo(color) < palette[best].DistanceTo(color))
                            best = i;

                    Assert.AreEqual(RGBColorUpdateQueue.COLOR_PALETTE[best].velocity, RGBColorUpdateQueue.ConvertColor(color), color.ToString());
                }
    }

    [TestMethod]
    [DataRow(0, 0, 0, 0)]
    [DataRow(255, 0, 0, 3)]
    [DataRow(85, 0, 0, 1)]
    [DataRow(86, 0, 0, 2)]
    [DataRow(170, 0, 0, 2)]
    [DataRow(255, 0, 64, 3)]
    [DataRow(255, 128, 0, 51)]
    [DataRow(255, 255, 0, 51)]
    [DataRow(0, 255, 0, 48)]
    [DataRow(0, 85, 0, 16)]
    [DataRow(0, 0, 255, 0)]
    [DataRow(0, 255, 255, 0)]
    [DataRow(255, 255, 255, 51)]
    [DataRow(128, 128, 128, 34)]
    [DataRow(1, 1, 1, 17)]
    [DataRow(255, 240, 240, 51)]
    public void LimitedColorsAreRedYellowOrGreen(int r, int g, int b, int expected)
        => Assert.AreEqual(expected, LimitedColorUpdateQueue.ConvertColor(Color.FromRgb((byte)r, (byte)g, (byte)b)));

    [TestMethod]
    [DataRow(_WinMM.MMSYSERR_BADDEVICEID, UpdateResult.DeviceGone)]
    [DataRow(_WinMM.MMSYSERR_INVALHANDLE, UpdateResult.DeviceGone)]
    [DataRow(_WinMM.MMSYSERR_NODRIVER, UpdateResult.DeviceGone)]
    [DataRow(_WinMM.MIDIERR_NODEVICE, UpdateResult.DeviceGone)]
    [DataRow(1u, UpdateResult.Retry)]
    [DataRow(67u, UpdateResult.Retry)]
    public void WriteErrorsAreMapped(uint result, UpdateResult expected) => Assert.AreEqual(expected, MidiUpdateQueue.GetResult(result));

    [TestMethod]
    public unsafe void TheCapsHaveTheLayoutOfWinMM()
    {
        _MidiOutCaps caps = default;
        byte* start = (byte*)&caps;

        Assert.AreEqual(8, (int)((byte*)caps.szPname - start));
        Assert.AreEqual(72, (int)((byte*)&caps.wTechnology - start));
        Assert.AreEqual(80, (int)((byte*)&caps.dwSupport - start));
        Assert.AreEqual(84, Unsafe.SizeOf<_MidiOutCaps>());
    }

    [TestMethod]
    public unsafe void TheHeaderHasTheLayoutOfWinMM()
    {
        _MidiHdr header = default;
        byte* start = (byte*)&header;
        int pointer = sizeof(nint);

        // The fields are not aligned
        Assert.AreEqual(pointer + 8, (int)((byte*)&header.dwUser - start));
        Assert.AreEqual((2 * pointer) + 8, (int)((byte*)&header.dwFlags - start));
        Assert.AreEqual((2 * pointer) + 12, (int)((byte*)&header.lpNext - start));
        Assert.AreEqual((4 * pointer) + 12, (int)((byte*)&header.dwOffset - start));
        Assert.AreEqual((12 * pointer) + 16, Unsafe.SizeOf<_MidiHdr>());
    }

    [TestMethod]
    [DataRow("Launchpad Pro", "F000202902102101F7,F000202902102C03F7", "F000202902102C00F7", 96)]
    [DataRow("Launchpad Open", "F000202902102101F7,F000202902102C03F7", "F000202902102C00F7", 96)]
    [DataRow("LPMiniMK3 MIDI", "F0002029020D0E01F7", "F0002029020D0E00F7", 80)]
    public async Task TheProgrammerModeIsOnlyUsedWhileTheColorsAreShown(string name, string start, string stop, int ledCount)
    {
        string[] startMessages = start.Split(',');
        TestMidiPorts ports = new();
        TestMidiPort[] all = [ports.Add(name, PRO_PATH), ports.Add($"MIDIOUT2 ({name})", PRO_PATH), ports.Add($"MIDIOUT3 ({name})", PRO_PATH)];
        TestMidiPort port = all[name == "Launchpad Open" ? 0 : 1];
        FakeTimeProvider time = new();
        await using NovationDeviceProvider provider = Provider(ports, time);
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);

        // It is one device and the other ports stay free
        IRGBDevice device = provider.Devices.Single();
        Assert.AreEqual(ledCount, device.Leds.Count);
        CollectionAssert.AreEqual(new[] { port }, all.Where(x => x.IsOpen).ToArray());

        async Task AssertIsShown()
        {
            SetColors(surface, device, RED);
            surface.Update();
            await WaitUntilAsync(() => AllAre(port, device, 5), time, TimeSpan.Zero);
            CollectionAssert.AreEqual(startMessages.Select(x => (0, x)).ToArray(), port.SysEx);
        }

        void AssertIsReturned()
        {
            Assert.IsFalse(port.IsOpen);
            Assert.IsTrue(AllAre(port, device, 0));
            Assert.AreEqual((port.Messages.Length, stop), port.SysEx.Last());
            Assert.HasCount(startMessages.Length + 1, port.SysEx);
            port.ClearMessages();
        }

        await AssertIsShown();
        await provider.ReleaseControlAsync();
        AssertIsReturned();

        await provider.ResumeControlAsync();
        await AssertIsShown();
        await provider.StopAsync();
        AssertIsReturned();

        Assert.IsTrue(all.Where(x => x != port).All(x => x.OpenCount == 0));
    }

    [TestMethod]
    public async Task ALaunchpadWhoseModeCannotBeSetIsTriedAgain()
    {
        TestMidiPorts ports = new();
        TestMidiPort pro = ports.Add(PRO_PORTS[1], PRO_PATH);
        pro.SysExResult = 1;
        FakeTimeProvider time = new();
        await using NovationDeviceProvider provider = Provider(ports, time);

        ProviderStartResult result = await provider.StartAsync();

        Assert.IsEmpty(result.Devices);
        Assert.AreEqual(ProviderProblemKind.DeviceFailed, result.Problems.Single().Kind);
        Assert.IsFalse(pro.IsOpen);

        pro.SysExResult = 0;
        await WaitUntilAsync(() => provider.Devices.Length == 1, time, POLL_INTERVAL);
        Assert.IsTrue(pro.IsOpen);
    }

    [TestMethod]
    public async Task TheLaunchpadsAreLoaded()
    {
        TestMidiPorts ports = new();
        TestMidiPort synth = ports.Add("Microsoft GS Wavetable Synth");
        TestMidiPort mk2 = ports.Add("Launchpad MK2", MK2_PATH);
        TestMidiPort s = ports.Add("Launchpad S");
        await using NovationDeviceProvider provider = Provider(ports, new FakeTimeProvider());

        Assert.AreEqual("Novation", provider.Name);
        Assert.IsTrue(provider.SupportsControlHandoff);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        IRGBDevice[] devices = [.. result.Devices.OrderBy(x => x.DeviceInfo.Model)];
        CollectionAssert.AreEqual(new[] { $"Novation:path:{MK2_PATH}/0", "Novation:model:Launchpad S/0" }, devices.Select(x => x.Id.ToString()).ToArray());
        CollectionAssert.AreEqual(new[] { 80, 80 }, devices.Select(x => x.Leds.Count).ToArray());

        NovationLaunchpadRGBDeviceInfo info = (NovationLaunchpadRGBDeviceInfo)devices[0].DeviceInfo;
        Assert.IsInstanceOfType<NovationLaunchpadRGBDevice>(devices[0]);
        Assert.AreEqual((RGBDeviceType.LedMatrix, "Novation", "Launchpad MK2", "Novation Launchpad MK2"), (info.DeviceType, info.Manufacturer, info.Model, info.DeviceName));
        Assert.AreEqual((NovationDevices.LaunchpadMK2, NovationColorCapabilities.RGB, "Launchpad MK2"), (info.NovationDevice, info.ColorCapabilities, info.PortName));
        Assert.AreEqual(new Rectangle(0, 0, 20, 20), devices[0].Leds[LedId.Custom1]!.Boundary);
        Assert.AreEqual(new Rectangle(160, 160, 20, 20), devices[0].Leds[LedId.Custom16]!.Boundary);

        Assert.IsTrue(mk2.IsOpen);
        Assert.IsTrue(s.IsOpen);
        Assert.IsFalse(synth.IsOpen);

        await provider.StopAsync();
        Assert.IsFalse(mk2.IsOpen);
        Assert.IsFalse(s.IsOpen);

        // The reset is only known by the first launchpads
        CollectionAssert.AreEqual(new[] { RESET_MESSAGE }, s.Messages);
        Assert.IsTrue(AllAre(mk2, devices[0], 0));
        Assert.HasCount(80, mk2.Messages);
    }

    [TestMethod]
    public async Task OnlyChangedVelocitiesAreSent()
    {
        TestMidiPorts ports = new();
        TestMidiPort mk2 = ports.Add("Launchpad MK2", MK2_PATH);
        FakeTimeProvider time = new();
        await using NovationDeviceProvider provider = Provider(ports, time);
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);

        IRGBDevice device = provider.Devices.Single();
        SetColors(surface, device, RED);
        await WaitUntilAsync(() => AllAre(mk2, device, 5), time, TimeSpan.Zero);
        Assert.HasCount(80, mk2.Messages);

        // The first one looks the same on the launchpad
        mk2.ClearMessages();
        SetColors(surface, device, RED, (0, Color.FromRgb(250, 0, 0)), (1, GREEN));
        await WaitUntilAsync(() => mk2.Messages.Length > 0, time, TimeSpan.Zero);

        NovationLedKey key = LaunchpadIdMapping.MK2.Mapping[device.Leds[1].Id];
        CollectionAssert.AreEqual(new[] { key.CreateMessage(21) }, mk2.Messages);
    }

    [TestMethod]
    public async Task TheColorsOfALimitedLaunchpadAreConverted()
    {
        TestMidiPorts ports = new();
        TestMidiPort s = ports.Add("Launchpad S");
        FakeTimeProvider time = new();
        await using NovationDeviceProvider provider = Provider(ports, time);
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);

        IRGBDevice device = provider.Devices.Single();
        SetColors(surface, device, GREEN);

        await WaitUntilAsync(() => AllAre(s, device, 48), time, TimeSpan.Zero);
    }

    [TestMethod]
    public async Task AWriteToAnUnpluggedLaunchpadDisconnectsIt()
    {
        TestMidiPorts ports = new();
        TestMidiPort mk2 = ports.Add("Launchpad MK2", MK2_PATH);
        FakeTimeProvider time = new();
        await using NovationDeviceProvider provider = Provider(ports, time);
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);

        IRGBDevice device = provider.Devices.Single();
        mk2.IsPluggedIn = false;
        SetColors(surface, device, RED);

        await WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Disconnected, time, TimeSpan.Zero);
        Assert.IsEmpty(mk2.Messages);
    }

    [TestMethod]
    public async Task ALaunchpadUsedByAnotherApplicationIsLoadedOnceItsFree()
    {
        TestMidiPorts ports = new();
        TestMidiPort mk2 = ports.Add("Launchpad MK2", MK2_PATH);
        mk2.IsUsed = true;
        FakeTimeProvider time = new();
        await using NovationDeviceProvider provider = Provider(ports, time);

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        Assert.IsEmpty(result.Devices);
        Assert.AreEqual(ProviderProblemKind.DeviceFailed, result.Problems.Single().Kind);

        mk2.IsUsed = false;
        await WaitUntilAsync(() => provider.Devices.Length == 1, time, POLL_INTERVAL);
        Assert.IsTrue(mk2.IsOpen);
    }

    [TestMethod]
    public async Task AReturningLaunchpadUsedByAnotherApplicationIsKept()
    {
        TestMidiPorts ports = new();
        TestMidiPort mk2 = ports.Add("Launchpad MK2", MK2_PATH);
        FakeTimeProvider time = new();
        await using NovationDeviceProvider provider = Provider(ports, time);
        await provider.StartAsync();
        IRGBDevice device = provider.Devices.Single();

        mk2.IsPluggedIn = false;
        await WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Disconnected, time, POLL_INTERVAL);

        mk2.IsUsed = true;
        mk2.IsPluggedIn = true;
        int refused = mk2.RefusedCount;
        await WaitUntilAsync(() => mk2.RefusedCount >= (refused + 3), time, POLL_INTERVAL);
        Assert.AreSame(device, provider.Devices.Single());
        Assert.AreEqual(DeviceConnectionState.Disconnected, device.ConnectionState);

        mk2.IsUsed = false;
        await WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Connected, time, POLL_INTERVAL);
        Assert.AreSame(device, provider.Devices.Single());
        Assert.IsTrue(mk2.IsOpen);
    }

    [TestMethod]
    public async Task TheControlIsReleasedByClosingThePorts()
    {
        TestMidiPorts ports = new();
        TestMidiPort mk2 = ports.Add("Launchpad MK2", MK2_PATH);
        FakeTimeProvider time = new();
        await using NovationDeviceProvider provider = Provider(ports, time);
        await using RGBSurface surface = TestSurface.Create();
        await surface.AddProviderAsync(provider);

        IRGBDevice device = provider.Devices.Single();
        SetColors(surface, device, RED);
        await WaitUntilAsync(() => AllAre(mk2, device, 5), time, TimeSpan.Zero);

        await provider.ReleaseControlAsync();

        Assert.AreEqual(DeviceConnectionState.Suspended, device.ConnectionState);
        Assert.IsFalse(mk2.IsOpen);
        Assert.IsTrue(AllAre(mk2, device, 0));

        // A launchpad plugged in now is left to the other application as well
        TestMidiPort pro = ports.Add(PRO_PORTS[1], PRO_PATH);
        await WaitUntilAsync(() => provider.Devices.Length == 2, time, POLL_INTERVAL);
        IRGBDevice proDevice = provider.Devices.Single(x => x != device);
        Assert.AreEqual(DeviceConnectionState.Suspended, proDevice.ConnectionState);
        Assert.IsFalse(pro.IsOpen);

        mk2.ClearMessages();
        await provider.ResumeControlAsync();

        Assert.AreEqual(DeviceConnectionState.Connected, device.ConnectionState);
        Assert.AreEqual(DeviceConnectionState.Connected, proDevice.ConnectionState);
        Assert.IsTrue(mk2.IsOpen);
        Assert.IsTrue(pro.IsOpen);

        // The resumed launchpad gets all its colors again
        surface.Update();
        await WaitUntilAsync(() => AllAre(mk2, device, 5), time, TimeSpan.Zero);
    }

    [TestMethod]
    public async Task AResumeFailsWhileAPortIsUsed()
    {
        TestMidiPorts ports = new();
        TestMidiPort mk2 = ports.Add("Launchpad MK2", MK2_PATH);
        TestMidiPort pro = ports.Add(PRO_PORTS[1], PRO_PATH);
        FakeTimeProvider time = new();
        await using NovationDeviceProvider provider = Provider(ports, time);
        await provider.StartAsync();

        await provider.ReleaseControlAsync();
        pro.IsUsed = true;

        await Assert.ThrowsExactlyAsync<RGBDeviceException>(() => provider.ResumeControlAsync());
        Assert.IsTrue(provider.Devices.All(x => x.ConnectionState == DeviceConnectionState.Suspended));
        Assert.IsFalse(mk2.IsOpen);
        Assert.IsFalse(pro.IsOpen);

        pro.IsUsed = false;
        await provider.ResumeControlAsync();

        Assert.IsTrue(provider.Devices.All(x => x.ConnectionState == DeviceConnectionState.Connected));
        Assert.IsTrue(mk2.IsOpen);
        Assert.IsTrue(pro.IsOpen);
    }

    [TestMethod]
    public async Task AStopEndsTheRelease()
    {
        TestMidiPorts ports = new();
        TestMidiPort mk2 = ports.Add("Launchpad MK2", MK2_PATH);
        await using NovationDeviceProvider provider = Provider(ports, new FakeTimeProvider());

        await provider.StartAsync();
        await provider.ReleaseControlAsync();
        await provider.StopAsync();

        await provider.StartAsync();
        Assert.AreEqual(DeviceConnectionState.Connected, provider.Devices.Single().ConnectionState);
        Assert.IsTrue(mk2.IsOpen);
    }

    #endregion
}
