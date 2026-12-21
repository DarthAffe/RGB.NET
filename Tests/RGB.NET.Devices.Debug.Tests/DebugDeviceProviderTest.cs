using System;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using HPPH;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Layout;

namespace RGB.NET.Devices.Debug.Tests;

[TestClass]
public class DebugDeviceProviderTest
{
    #region Constants

    private static readonly TimeSpan STEP = TimeSpan.FromMilliseconds(100);
    private static readonly Color RED = new(1f, 1, 0, 0);
    private static readonly Color BLUE = new(1f, 0, 0, 1);

    #endregion

    #region Tests

    [TestMethod]
    public async Task DevicesAreBuiltFromTheirLayout()
    {
        await using DebugDeviceProvider provider = Create(new FakeTimeProvider());
        DeviceId keyboardId = provider.SimulateArrive(Keyboard(), "keyboard");
        DeviceId otherId = provider.SimulateArrive(new DeviceLayout { Leds = [Led("Mouse1", 0)] }, "other");

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Ready, result.State);
        Assert.AreEqual(new DeviceId("Debug", "keyboard"), keyboardId);
        CollectionAssert.AreEqual(new[] { keyboardId, otherId }, result.Devices.Select(x => x.Id).ToArray());

        DebugRGBDevice keyboard = Assert.IsInstanceOfType<DebugRGBDevice>(result.Devices[0]);
        Assert.AreEqual(RGBDeviceType.Keyboard, keyboard.DeviceInfo.DeviceType);
        Assert.AreEqual("Test Keyboard", keyboard.DeviceInfo.DeviceName);
        Assert.AreEqual(new Size(30, 10), keyboard.Size);
        CollectionAssert.AreEqual(new[] { LedId.Keyboard_Escape, LedId.Keyboard_F1, LedId.Keyboard_F2 }, keyboard.Leds.Select(x => x.Id).ToArray());
        Assert.AreEqual(new Point(10, 0), keyboard.Leds[LedId.Keyboard_F1].Location);

        // Layouts without type, vendor and model still give a device
        IRGBDevice other = result.Devices[1];
        Assert.AreEqual(RGBDeviceType.Unknown, other.DeviceInfo.DeviceType);
        Assert.AreEqual("RGB.NET Debug", other.DeviceInfo.DeviceName);
    }

    [TestMethod]
    public async Task DevicesArriveDepartAndReturn()
    {
        FakeTimeProvider time = new();
        await using DebugDeviceProvider provider = Create(time);
        await provider.StartAsync();

        DeviceId id = provider.SimulateArrive(Keyboard(), "keyboard");
        await TestTime.AdvanceUntilAsync(time, STEP, () => provider.Devices.Length == 1);
        IRGBDevice device = provider.Devices[0];

        provider.SimulateDepart(id);
        provider.SimulateDepart(new DeviceId("Debug", "unknown"));
        await TestTime.AdvanceUntilAsync(time, STEP, () => device.ConnectionState == DeviceConnectionState.Disconnected);

        // The same LEDs reuse the known device, other LEDs replace it
        provider.SimulateArrive(Keyboard(), "keyboard");
        await TestTime.AdvanceUntilAsync(time, STEP, () => device.ConnectionState == DeviceConnectionState.Connected);
        Assert.AreSame(device, provider.Devices.Single());

        provider.SimulateArrive(new DeviceLayout { Leds = [Led("Keyboard_Escape", 0)] }, "keyboard");
        await TestTime.AdvanceUntilAsync(time, STEP, () => provider.Devices.Single() != device);
        Assert.AreEqual(DeviceConnectionState.Removed, device.ConnectionState);
        Assert.HasCount(1, provider.Devices.Single().Leds);
    }

    [TestMethod]
    public async Task KeyboardsHaveTheirLayouts()
    {
        await using DebugDeviceProvider provider = Create(new FakeTimeProvider());
        DeviceId isoId = provider.SimulateArrive(KeyboardWithIsoVariant(), "iso", KeyboardLayoutType.ISO, "DE");
        DeviceId ansiId = provider.SimulateArrive(KeyboardWithIsoVariant(), "ansi", KeyboardLayoutType.ANSI);
        DeviceId plainId = provider.SimulateArrive(Keyboard(), "plain");
        DeviceId otherId = provider.SimulateArrive(new DeviceLayout { Leds = [Led("Mouse1", 0)] }, "other");

        ProviderStartResult result = await provider.StartAsync();

        IRGBDevice iso = result.Devices.Single(x => x.Id == isoId);
        IKeyboardDeviceInfo isoInfo = Assert.IsInstanceOfType<IKeyboardDeviceInfo>(iso.DeviceInfo);
        Assert.AreEqual(KeyboardLayoutType.ISO, isoInfo.Layout);
        Assert.AreEqual("DE", isoInfo.LogicalLayout);
        CollectionAssert.AreEqual(new[] { LedId.Keyboard_Escape, LedId.Keyboard_F1, LedId.Keyboard_F2, LedId.Keyboard_NonUsBackslash }, iso.Leds.Select(x => x.Id).ToArray());
        Assert.AreEqual(new Point(15, 0), iso.Leds[LedId.Keyboard_F1].Location);

        IRGBDevice ansi = result.Devices.Single(x => x.Id == ansiId);
        IKeyboardDeviceInfo ansiInfo = Assert.IsInstanceOfType<IKeyboardDeviceInfo>(ansi.DeviceInfo);
        Assert.AreEqual(KeyboardLayoutType.ANSI, ansiInfo.Layout);
        Assert.IsNull(ansiInfo.LogicalLayout);
        Assert.HasCount(3, ansi.Leds);

        // Keyboards without layouts are still keyboards, other devices are not
        IKeyboardDeviceInfo plainInfo = Assert.IsInstanceOfType<IKeyboardDeviceInfo>(result.Devices.Single(x => x.Id == plainId).DeviceInfo);
        Assert.AreEqual(KeyboardLayoutType.Unknown, plainInfo.Layout);
        Assert.IsNull(plainInfo.LogicalLayout);
        Assert.IsNotInstanceOfType<IKeyboardDeviceInfo>(result.Devices.Single(x => x.Id == otherId).DeviceInfo);
    }

    [TestMethod]
    public async Task KeyboardsReturningWithOtherLayoutsAreReplaced()
    {
        FakeTimeProvider time = new();
        await using DebugDeviceProvider provider = Create(time);
        await provider.StartAsync();

        DeviceId id = provider.SimulateArrive(Keyboard(), "keyboard", KeyboardLayoutType.ISO, "DE");
        await TestTime.AdvanceUntilAsync(time, STEP, () => provider.Devices.Length == 1);
        IRGBDevice device = provider.Devices[0];

        // The same layouts reuse the known device
        provider.SimulateDepart(id);
        await TestTime.AdvanceUntilAsync(time, STEP, () => device.ConnectionState == DeviceConnectionState.Disconnected);
        provider.SimulateArrive(Keyboard(), "keyboard", KeyboardLayoutType.ISO, "DE");
        await TestTime.AdvanceUntilAsync(time, STEP, () => device.ConnectionState == DeviceConnectionState.Connected);
        Assert.AreSame(device, provider.Devices.Single());

        // Another logical layout with the same LEDs replaces it
        provider.SimulateDepart(id);
        await TestTime.AdvanceUntilAsync(time, STEP, () => device.ConnectionState == DeviceConnectionState.Disconnected);
        provider.SimulateArrive(Keyboard(), "keyboard", KeyboardLayoutType.ISO, "UK");
        await TestTime.AdvanceUntilAsync(time, STEP, () => (provider.Devices.Length == 1) && (provider.Devices[0] != device));

        Assert.AreEqual(DeviceConnectionState.Removed, device.ConnectionState);
        Assert.AreEqual("UK", ((IKeyboardDeviceInfo)provider.Devices.Single().DeviceInfo).LogicalLayout);
    }

    [TestMethod]
    public async Task WritesAreRecorded()
    {
        await using RGBSurface surface = new();
        await using DebugDeviceProvider provider = Create(new FakeTimeProvider());
        DeviceId id = provider.SimulateArrive(Keyboard(), "keyboard");
        await surface.AddProviderAsync(provider);
        IRGBDevice device = surface.Devices.Single();

        device.Submit([RED, RED, RED]);
        surface.Update();
        await TestTime.WaitUntilAsync(() => provider.GetWrites(id).Length == 3);

        device.Submit([RED, BLUE, RED]);
        surface.Update();
        await TestTime.WaitUntilAsync(() => provider.GetWrites(id).Length == 4);

        ColorBGRA red = new(0, 0, 255, 255);
        ColorBGRA blue = new(255, 0, 0, 255);
        RecordedWrite[] expected = [new(1, 0, red), new(1, 1, red), new(1, 2, red), new(2, 1, blue)];
        CollectionAssert.AreEqual(expected, provider.GetWrites(id).ToArray());
        Assert.IsEmpty(provider.GetWrites(new DeviceId("Debug", "unknown")));

        provider.ClearWrites();
        Assert.IsEmpty(provider.GetWrites(id));

        device.Submit([BLUE, BLUE, RED]);
        surface.Update();
        await TestTime.WaitUntilAsync(() => provider.GetWrites(id).Length == 1);
        Assert.AreEqual(new RecordedWrite(1, 0, blue), provider.GetWrites(id)[0]);
    }

    [TestMethod]
    public async Task FailedWritesDisconnectTheDevice()
    {
        FakeTimeProvider time = new();
        await using RGBSurface surface = new();
        await using DebugDeviceProvider provider = Create(time);
        DeviceId id = provider.SimulateArrive(Keyboard(), "keyboard");
        await surface.AddProviderAsync(provider);
        IRGBDevice device = surface.Devices.Single();
        ConcurrentQueue<DeviceConnectionChangedEventArgs> changes = new();
        device.ConnectionChanged += (_, args) => changes.Enqueue(args);

        provider.FailNextWrites(id, 3);
        device.Submit([RED, RED, RED]);
        surface.Update();

        // The device is still present, it is rebound and the write is sent again
        // A retry can still succeed before the device is paused, the rebind might send a second write
        await TestTime.AdvanceUntilAsync(time, STEP, () => (provider.GetWrites(id).Length >= 3) && (changes.Count == 2));

        CollectionAssert.AreEqual(new[] { ConnectionChangeReason.WriteFailures, ConnectionChangeReason.Rebound }, changes.Select(x => x.Reason).ToArray());
        Assert.AreEqual(DeviceConnectionState.Connected, device.ConnectionState);
        CollectionAssert.AreEqual(new[] { 0, 1, 2 }, provider.GetWrites(id).Where(x => x.WriteNumber == 1).Select(x => x.Slot).ToArray());
    }

    [TestMethod]
    public async Task ADeviceThatCannotBeWrittenDoesNotFlap()
    {
        FakeTimeProvider time = new();
        await using RGBSurface surface = new();
        await using DebugDeviceProvider provider = Create(time);
        DeviceId id = provider.SimulateArrive(Keyboard(), "keyboard");
        await surface.AddProviderAsync(provider);
        IRGBDevice device = surface.Devices.Single();
        ConcurrentQueue<DeviceConnectionChangedEventArgs> changes = new();
        device.ConnectionChanged += (_, args) => changes.Enqueue(args);

        provider.FailNextWrites(id, int.MaxValue);
        device.Submit([RED, RED, RED]);
        surface.Update();

        // A minute of failing writes, without a delay that were about 4.4 changes per second
        DateTimeOffset end = time.GetUtcNow() + TimeSpan.FromMinutes(1);
        await TestTime.AdvanceUntilAsync(time, TimeSpan.FromMilliseconds(250), () => time.GetUtcNow() >= end);

        // 1 + 2 + 4 + 8 + 16 + 30 s, so at most six disconnects and reconnects
        Assert.IsGreaterThanOrEqualTo(4, changes.Count);
        Assert.IsLessThanOrEqualTo(12, changes.Count);
        Assert.IsTrue(changes.All(x => x.Reason is ConnectionChangeReason.WriteFailures or ConnectionChangeReason.Rebound));
    }

    [TestMethod]
    public async Task FailedWritesDisconnectTheDeviceWithoutWatching()
    {
        FakeTimeProvider time = new();
        DebugDeviceProviderOptions options = new() { TimeProvider = time };
        options.Watch.Enabled = false;
        await using RGBSurface surface = new();
        await using DebugDeviceProvider provider = new(options);
        DeviceId id = provider.SimulateArrive(Keyboard(), "keyboard");
        await surface.AddProviderAsync(provider);
        IRGBDevice device = surface.Devices.Single();
        ConcurrentQueue<DeviceConnectionChangedEventArgs> changes = new();
        device.ConnectionChanged += (_, args) => changes.Enqueue(args);

        // Nothing is watched, a new device is not picked up on its own
        provider.SimulateArrive(Keyboard(), "other");
        time.Advance(TimeSpan.FromSeconds(10));
        await Task.Delay(50);
        Assert.HasCount(1, provider.Devices);

        provider.FailNextWrites(id, options.Watch.FailuresUntilDisconnected);
        device.Submit([RED, RED, RED]);
        surface.Update();

        // The failures ask for a snapshot, which brings the device back
        await TestTime.AdvanceUntilAsync(time, STEP, () => changes.Count == 2);

        CollectionAssert.AreEqual(new[] { ConnectionChangeReason.WriteFailures, ConnectionChangeReason.Rebound }, changes.Select(x => x.Reason).ToArray());
        Assert.AreEqual(DeviceConnectionState.Connected, device.ConnectionState);
        Assert.HasCount(2, provider.Devices);
    }

    [TestMethod]
    public async Task GoneDeviceIsDisconnectedRightAway()
    {
        await using RGBSurface surface = new();
        await using DebugDeviceProvider provider = Create(new FakeTimeProvider());
        DeviceId id = provider.SimulateArrive(Keyboard(), "keyboard");
        await surface.AddProviderAsync(provider);
        IRGBDevice device = surface.Devices.Single();
        ConcurrentQueue<DeviceConnectionChangedEventArgs> changes = new();
        device.ConnectionChanged += (_, args) => changes.Enqueue(args);

        provider.FailNextWrites(id, 1, UpdateResult.DeviceGone);
        device.Submit([RED, RED, RED]);
        surface.Update();

        await TestTime.WaitUntilAsync(() => !changes.IsEmpty);
        Assert.AreEqual(DeviceConnectionState.Disconnected, device.ConnectionState);
        Assert.AreEqual(ConnectionChangeReason.Departed, changes.Single().Reason);
        Assert.IsEmpty(provider.GetWrites(id));
    }

    [TestMethod]
    public async Task LostSessionDisconnectsUntilItsRestored()
    {
        FakeTimeProvider time = new();
        await using DebugDeviceProvider provider = Create(time);
        provider.SimulateArrive(Keyboard(), "keyboard");
        await provider.StartAsync();
        IRGBDevice device = provider.Devices.Single();
        ConcurrentQueue<DeviceConnectionChangedEventArgs> changes = new();
        device.ConnectionChanged += (_, args) => changes.Enqueue(args);

        provider.SimulateSessionLost();
        await TestTime.WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Disconnected);

        // Connecting fails while the session is lost
        await TestTime.AdvanceUntilAsync(time, STEP, () => provider.State == ProviderState.Unavailable);
        Assert.AreEqual(DeviceConnectionState.Disconnected, device.ConnectionState);

        provider.SimulateSessionRestored();
        await TestTime.AdvanceUntilAsync(time, STEP, () => changes.Count == 2);

        Assert.AreEqual(DeviceConnectionState.Connected, device.ConnectionState);
        Assert.AreEqual(ProviderState.Ready, provider.State);
        Assert.AreSame(device, provider.Devices.Single());
        CollectionAssert.AreEqual(new[] { ConnectionChangeReason.SessionLost, ConnectionChangeReason.SessionRestored }, changes.Select(x => x.Reason).ToArray());
    }

    [TestMethod]
    public async Task LostSessionMakesTheStartUnavailable()
    {
        await using DebugDeviceProvider provider = Create(new FakeTimeProvider());
        provider.SimulateArrive(Keyboard(), "keyboard");
        provider.SimulateSessionLost();

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Unavailable, result.State);
        Assert.AreEqual(ProviderProblemKind.ServiceUnavailable, result.Problems.Single().Kind);
        Assert.IsEmpty(result.Devices);
    }

    [TestMethod]
    public void TheNameIsTheProviderPartOfTheIds()
    {
        using DebugDeviceProvider provider = new(new DebugDeviceProviderOptions { Name = "Second" });

        Assert.AreEqual("Second", provider.Name);
        Assert.AreEqual(new DeviceId("Second", "keyboard"), provider.SimulateArrive(Keyboard(), "keyboard"));
        Assert.ThrowsExactly<ArgumentException>(() => new DebugDeviceProvider(new DebugDeviceProviderOptions { Name = "a:b" }));
    }

    [TestMethod]
    public async Task WritesAreOnlyRecordedIfWanted()
    {
        await using RGBSurface surface = new();
        await using DebugDeviceProvider provider = new(new DebugDeviceProviderOptions { TimeProvider = new FakeTimeProvider() });
        DeviceId id = provider.SimulateArrive(Keyboard(), "keyboard");
        await surface.AddProviderAsync(provider);
        IRGBDevice device = surface.Devices.Single();

        device.Submit([RED, RED, RED]);
        surface.Update();

        // The failing write comes after the first one
        provider.FailNextWrites(id, 1, UpdateResult.DeviceGone);
        device.Submit([BLUE, BLUE, BLUE]);
        surface.Update();
        await TestTime.WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Disconnected);

        Assert.IsEmpty(provider.GetWrites(id));
    }

    [TestMethod]
    public async Task ControlHandoffFollowsTheOptions()
    {
        await using DebugDeviceProvider withoutHandoff = Create(new FakeTimeProvider());
        await using DebugDeviceProvider provider = new(new DebugDeviceProviderOptions { TimeProvider = new FakeTimeProvider(), SupportsControlHandoff = true });
        provider.SimulateArrive(Keyboard(), "keyboard");
        await provider.StartAsync();

        await provider.ReleaseControlAsync();

        Assert.IsFalse(withoutHandoff.SupportsControlHandoff);
        Assert.AreEqual(DeviceConnectionState.Suspended, provider.Devices.Single().ConnectionState);
    }

    [TestMethod]
    public async Task ArgumentsAreChecked()
    {
        await using DebugDeviceProvider provider = Create(new FakeTimeProvider());
        DeviceId id = new("Debug", "keyboard");

        Assert.ThrowsExactly<ArgumentNullException>(() => provider.SimulateArrive(null, "keyboard"));
        Assert.ThrowsExactly<ArgumentNullException>(() => provider.SimulateArrive(null, "keyboard", KeyboardLayoutType.ISO));
        Assert.ThrowsExactly<ArgumentException>(() => provider.SimulateArrive(new DeviceLayout { Type = RGBDeviceType.Mouse }, "mouse", KeyboardLayoutType.ISO));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => provider.FailNextWrites(id, -1));
        Assert.ThrowsExactly<ArgumentException>(() => provider.FailNextWrites(id, 1, UpdateResult.Ok));
    }

    #endregion

    #region Methods

    private static DebugDeviceProvider Create(FakeTimeProvider time) => new(new DebugDeviceProviderOptions { TimeProvider = time, RecordWrites = true });

    private static DeviceLayout Keyboard()
        => new()
           {
               Vendor = "Test",
               Model = "Keyboard",
               Type = RGBDeviceType.Keyboard,
               Width = 30,
               Height = 10,
               Leds = [Led("Keyboard_Escape", 0), Led("Keyboard_F1", 10), Led("Keyboard_F2", 20)]
           };

    private static DeviceLayout KeyboardWithIsoVariant()
        => new()
           {
               Vendor = "Test",
               Model = "Keyboard",
               Type = RGBDeviceType.Keyboard,
               Width = 30,
               Height = 10,
               Leds = [Led("Keyboard_Escape", 0), Led("Keyboard_F1", 10), Led("Keyboard_F2", 20)],
               Variants = ImmutableDictionary<KeyboardLayoutType, LayoutVariant>.Empty
                                                                                 .Add(KeyboardLayoutType.ISO, new LayoutVariant { Leds = [Led("Keyboard_F1", 15), Led("Keyboard_NonUsBackslash", 30)] })
           };

    private static LedLayout Led(string id, float x) => new() { Id = id, X = x, Width = 10, Height = 10 };

    #endregion
}
