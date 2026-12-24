using System;
using System.Collections.Immutable;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.Asus;
using RGB.NET.Devices.Asus.Native;
using RGB.NET.Devices.Tests.Contract;

namespace RGB.NET.Devices.Tests.Asus;

[TestClass]
public class AsusDeviceProviderTest
{
    #region Helper

    private static AsusSdkDevice Device(AsusDeviceType type, string name, int lightCount) => new(name, type, lightCount, []);

    private static AsusSdkDevice Keyboard(AsusDeviceType type, string name, int lightCount, params ushort[] keyCodes) => new(name, type, lightCount, [.. keyCodes]);

    private static AsusDeviceDescriptor[] Describe(params AsusSdkDevice[] devices) => Describe([], devices);

    private static AsusDeviceDescriptor[] Describe(AsusKeyboardExtraMapping[] extraMappings, params AsusSdkDevice[] devices) => [.. AsusDeviceDescriptor.Describe("Asus", devices, extraMappings)];

    private static (LedId id, AsusLedKey key) Light(LedId id, int index) => (id, new AsusLedKey(AsusLedType.Light, index));

    private static (LedId id, AsusLedKey key) Key(LedId id, AsusLedId code) => (id, new AsusLedKey(AsusLedType.Key, (int)code));

    private static void RunInSta(Action action)
    {
        ExceptionDispatchInfo error = null;
        Thread thread = new(() =>
        {
            try { action(); }
            catch (Exception ex) { error = ExceptionDispatchInfo.Capture(ex); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        error?.Throw();
    }

    #endregion

    #region Tests

    [TestMethod]
    public void DevicesAreToldApartByTheirNameAndOrder()
    {
        AsusDeviceDescriptor[] descriptors = Describe(Device(AsusDeviceType.MB_ADDRESABLE, "AddressableStrip 1", 30),
                                                      Device(AsusDeviceType.DRAM_RGB, "DRAM", 8),
                                                      Device(AsusDeviceType.DRAM_RGB, "DRAM", 8),
                                                      Device(AsusDeviceType.MB_ADDRESABLE, "AddressableStrip 2", 30));

        CollectionAssert.AreEqual(new[] { "model:AddressableStrip 1/0", "model:DRAM/0", "model:DRAM/1", "model:AddressableStrip 2/0" }, descriptors.Select(x => x.Id.HardwareKey).ToArray());
        Assert.IsTrue(descriptors.All(x => x.Id.Provider == "Asus"));
    }

    [TestMethod]
    public void ControlCharactersAreNoPartOfTheKey()
    {
        AsusDeviceDescriptor[] descriptors = Describe(Device(AsusDeviceType.DRAM_RGB, "DRAM", 8), Device(AsusDeviceType.DRAM_RGB, "DR\u0001AM", 8));

        CollectionAssert.AreEqual(new[] { "model:DRAM/0", "model:DRAM/1" }, descriptors.Select(x => x.Id.HardwareKey).ToArray());
    }

    [TestMethod]
    [DataRow(AsusDeviceType.MB_RGB, RGBDeviceType.Mainboard, LedId.Mainboard1)]
    [DataRow(AsusDeviceType.MB_ADDRESABLE, RGBDeviceType.LedStripe, LedId.LedStripe1)]
    [DataRow(AsusDeviceType.VGA_RGB, RGBDeviceType.GraphicsCard, LedId.GraphicsCard1)]
    [DataRow(AsusDeviceType.HEADSET_RGB, RGBDeviceType.Headset, LedId.Headset1)]
    [DataRow(AsusDeviceType.DRAM_RGB, RGBDeviceType.DRAM, LedId.DRAM1)]
    [DataRow(AsusDeviceType.KEYBOARD_5ZONE_RGB, RGBDeviceType.Keyboard, LedId.Keyboard_Custom1)]
    [DataRow(AsusDeviceType.NB_KB_4ZONE_RGB, RGBDeviceType.Keyboard, LedId.Keyboard_Custom1)]
    [DataRow(AsusDeviceType.MOUSE_RGB, RGBDeviceType.Mouse, LedId.Mouse1)]
    [DataRow(AsusDeviceType.TERMINAL_RGB, RGBDeviceType.LedController, LedId.Custom1)]
    [DataRow(AsusDeviceType.CHASSIS_RGB, RGBDeviceType.Chassis, LedId.Chassis1)]
    [DataRow((AsusDeviceType)0x12345, RGBDeviceType.Unknown, LedId.Unknown1)]
    public void LightsAreNumberedFromTheFirstLedOfTheType(AsusDeviceType type, RGBDeviceType expectedType, LedId firstLed)
    {
        AsusDeviceDescriptor descriptor = Describe(Device(type, "Test", 3)).Single();

        Assert.AreEqual(expectedType, descriptor.DeviceType);
        Assert.AreEqual(type, descriptor.AsusDeviceType);
        CollectionAssert.AreEqual(new[] { Light(firstLed, 0), Light(firstLed + 1, 1), Light(firstLed + 2, 2) }, descriptor.Leds.ToArray());
        Assert.IsTrue(descriptor.LedMapping.IsFrozen);
        Assert.AreEqual(new AsusLedKey(AsusLedType.Light, 2), descriptor.LedMapping[firstLed + 2]);
    }

    [TestMethod]
    [DataRow(AsusDeviceType.MB_RGB, 40, 8)]
    [DataRow(AsusDeviceType.HEADSET_RGB, 40, 8)]
    [DataRow(AsusDeviceType.KEYBOARD_5ZONE_RGB, 19, 19)]
    [DataRow(AsusDeviceType.MOUSE_RGB, 10, 10)]
    [DataRow(AsusDeviceType.MB_ADDRESABLE, 10, 10)]
    public void TheLedsHaveTheSizeOfTheirType(AsusDeviceType type, int width, int height)
        => Assert.AreEqual(new Size(width, height), Describe(Device(type, "Test", 1)).Single().LedSize);

    [TestMethod]
    public void UselessNamesAreReplaced()
    {
        AsusDeviceDescriptor[] descriptors = Describe(Device(AsusDeviceType.MB_RGB, "Mainboard", 4),
                                                      Keyboard(AsusDeviceType.NB_KB_RGB, "NotebookKeyboard", 0),
                                                      Device(AsusDeviceType.NB_KB_4ZONE_RGB, "NotebookKeyboard", 4),
                                                      Keyboard(AsusDeviceType.KEYBOARD_RGB, "ROG Strix Scope", 0),
                                                      Device(AsusDeviceType.MOUSE_RGB, "NotebookKeyboard", 1));

        CollectionAssert.AreEqual(new[] { "Motherboard", "Keyboard", "Keyboard", "ROG Strix Scope", "NotebookKeyboard" }, descriptors.Select(x => x.Model).ToArray());
        Assert.IsTrue(descriptors.All(x => x.Manufacturer == "Asus"));

        // The key stays the name of the SDK
        Assert.AreEqual("model:NotebookKeyboard/1", descriptors[2].Id.HardwareKey);
    }

    [TestMethod]
    public void KeyboardKeysAreMappedByTheirCode()
    {
        AsusDeviceDescriptor descriptor = Describe(Keyboard(AsusDeviceType.KEYBOARD_RGB, "Test", 100,
                                                            (ushort)AsusLedId.KEY_ESCAPE, 0x999, (ushort)AsusLedId.KEY_A, (ushort)AsusLedId.KEY_ESCAPE, 0x998)).Single();

        Assert.AreEqual(RGBDeviceType.Keyboard, descriptor.DeviceType);
        CollectionAssert.AreEqual(new[]
                                  {
                                      Key(LedId.Keyboard_Escape, AsusLedId.KEY_ESCAPE),
                                      (LedId.Unknown1, new AsusLedKey(AsusLedType.Key, 0x999)),
                                      Key(LedId.Keyboard_A, AsusLedId.KEY_A),
                                      (LedId.Unknown2, new AsusLedKey(AsusLedType.Key, 0x998))
                                  }, descriptor.Leds.ToArray());
    }

    [TestMethod]
    public void NotebookKeyboardsAreMappedByTheirCode()
    {
        AsusDeviceDescriptor descriptor = Describe(Keyboard(AsusDeviceType.NB_KB_RGB, "Test", 10, (ushort)AsusLedId.KEY_FN, (ushort)AsusLedId.UNDOCUMENTED_2)).Single();

        CollectionAssert.AreEqual(new[] { Key(LedId.Keyboard_Function, AsusLedId.KEY_FN), Key(LedId.Keyboard_NonUsTilde, AsusLedId.KEY_OEM_102) }, descriptor.Leds.ToArray());
    }

    [TestMethod]
    public void ExtraMappingsAddTheLightsOfTheFirstMatch()
    {
        LedMapping<int> extra = new()
                                {
                                    { LedId.Keyboard_Custom50, 3 },
                                    { LedId.Keyboard_Escape, 4 },
                                    { LedId.Keyboard_Custom51, 10 },
                                    { LedId.LedStripe1, 9 }
                                };
        AsusKeyboardExtraMapping[] extraMappings =
        [
            new(new Regex("Other"), new LedMapping<int> { { LedId.Keyboard_Custom60, 1 } }),
            new(new Regex("Test.*"), extra),
            new(new Regex("Test"), new LedMapping<int> { { LedId.Keyboard_Custom61, 2 } })
        ];

        AsusDeviceDescriptor descriptor = Describe(extraMappings, Keyboard(AsusDeviceType.NB_KB_RGB, "Test Notebook", 10, (ushort)AsusLedId.KEY_ESCAPE)).Single();

        // The escape key is already mapped and the notebook has only 10 lights
        CollectionAssert.AreEqual(new[] { Key(LedId.Keyboard_Escape, AsusLedId.KEY_ESCAPE), Light(LedId.Keyboard_Custom50, 3), Light(LedId.LedStripe1, 9) }, descriptor.Leds.ToArray());
    }

    [TestMethod]
    public void ExtraMappingsAreOnlyUsedForKeyboardsWithKeys()
    {
        AsusKeyboardExtraMapping[] extraMappings = [new(new Regex("Test"), new LedMapping<int> { { LedId.Keyboard_Custom50, 0 } })];

        AsusDeviceDescriptor descriptor = Describe(extraMappings, Device(AsusDeviceType.KEYBOARD_5ZONE_RGB, "Test", 2)).Single();

        CollectionAssert.AreEqual(new[] { Light(LedId.Keyboard_Custom1, 0), Light(LedId.Keyboard_Custom2, 1) }, descriptor.Leds.ToArray());
    }

    [TestMethod]
    public void TheDefaultExtraMappingsMatchTheirNotebooks()
    {
        AsusDeviceProviderOptions options = new();

        AsusDeviceDescriptor descriptor = Describe([.. options.KeyboardExtraLedMappings], Keyboard(AsusDeviceType.NB_KB_RGB, "ROG Strix G513QM", 175)).Single();

        Assert.AreEqual(LedMappings.ROGStrixG15.Count, descriptor.Leds.Length);
        Assert.AreEqual(new AsusLedKey(AsusLedType.Light, 174), descriptor.LedMapping[LedId.LedStripe1]);
        Assert.IsTrue(options.KeyboardExtraLedMappings[0].Regex.IsMatch("ROG Zephyrus Duo 15 SE GX551QS"));
    }

    [TestMethod]
    public void TheTablesAreFrozen()
    {
        Assert.IsTrue(LedMappings.KeyboardMapping.IsFrozen);
        Assert.IsTrue(LedMappings.ROGZephyrusDuo15.IsFrozen);
        Assert.IsTrue(LedMappings.ROGStrixG15.IsFrozen);
        Assert.AreEqual(AsusLedId.KEY_ESCAPE, LedMappings.KeyboardMapping[LedId.Keyboard_Escape]);
        Assert.ThrowsExactly<InvalidOperationException>(() => LedMappings.ROGStrixG15.Add(LedId.Keyboard_Custom100, 200));
    }

    [TestMethod]
    public void AnotherLedSetHasAnotherSignature()
    {
        AsusDeviceDescriptor strip30 = Describe(Device(AsusDeviceType.MB_ADDRESABLE, "Strip", 30)).Single();
        AsusDeviceDescriptor strip30Again = Describe(Device(AsusDeviceType.MB_ADDRESABLE, "Strip", 30)).Single();
        AsusDeviceDescriptor strip60 = Describe(Device(AsusDeviceType.MB_ADDRESABLE, "Strip", 60)).Single();

        Assert.IsNotNull(strip30.LedSignature);
        Assert.AreEqual(strip30.LedSignature, strip30Again.LedSignature);
        Assert.AreNotEqual(strip30.LedSignature, strip60.LedSignature);
    }

    [TestMethod]
    public void TheDeviceInfoDescribesTheDevice()
    {
        AsusKeyboardRGBDeviceInfo info = new(Describe(Keyboard(AsusDeviceType.NB_KB_RGB, "NotebookKeyboard", 0)).Single(), "Asus Keyboard");

        Assert.AreEqual(("Asus Keyboard", "Asus", "Keyboard", RGBDeviceType.Keyboard), (info.DeviceName, info.Manufacturer, info.Model, info.DeviceType));
        Assert.AreEqual(AsusDeviceType.NB_KB_RGB, info.AsusDeviceType);
        Assert.AreEqual(KeyboardLayoutType.Unknown, info.Layout);
    }

    [TestMethod]
    [DataRow(unchecked((int)0x80010108), UpdateResult.SessionLost)]
    [DataRow(unchecked((int)0x800706BA), UpdateResult.SessionLost)]
    [DataRow(unchecked((int)0x800706BE), UpdateResult.SessionLost)]
    [DataRow(unchecked((int)0x800401FD), UpdateResult.SessionLost)]
    [DataRow(unchecked((int)0x80004005), UpdateResult.Retry)]
    [DataRow(unchecked((int)0x80070057), UpdateResult.Retry)]
    public void WriteErrorsAreMapped(int hResult, UpdateResult expected)
        => Assert.AreEqual(expected, AsusUpdateQueue.GetResult(hResult));

    [TestMethod]
    public void InvalidOptionsAreRejected()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new AsusDeviceProvider(new AsusDeviceProviderOptions { KeyboardExtraLedMappings = null! }));
        Assert.ThrowsExactly<ArgumentException>(() => new AsusDeviceProvider(new AsusDeviceProviderOptions { KeyboardExtraLedMappings = [null!] }));
    }

    [TestMethod]
    public void TheProviderStartsStopped()
    {
        using AsusDeviceProvider provider = new();

        Assert.AreEqual("Asus", provider.Name);
        Assert.AreEqual(ProviderState.Stopped, provider.State);
        Assert.IsTrue(provider.SupportsControlHandoff);
    }

    [TestMethod]
    public async Task TheControlIsHandedBackAndTakenAgain()
    {
        await using AsusFixture fixture = new();
        await fixture.Surface.AddProviderAsync(fixture.Provider);
        IRGBDevice device = fixture.Provider.Devices.Single();
        Assert.IsTrue(fixture.Sdk.IsControlled);

        await fixture.Provider.ReleaseControlAsync();
        Assert.IsFalse(fixture.Sdk.IsControlled);

        // Nothing is applied while Aura shows its own effects
        device.Submit([.. Enumerable.Repeat(ProviderFixture.COLOR, device.Leds.Count)]);
        fixture.Surface.Update();

        await fixture.Provider.ResumeControlAsync();
        Assert.IsTrue(fixture.Sdk.IsControlled);
        await fixture.WaitUntilAsync(() => fixture.HasReceived(device), "the colors are received");
        Assert.AreEqual(0, fixture.Sdk.UncontrolledApplies);
    }

    [TestMethod]
    public async Task ARestartOfTheAuraServiceIsNoticedWhileTheColorsDontChange()
    {
        await using AsusFixture fixture = new();
        await fixture.Surface.AddProviderAsync(fixture.Provider);
        IRGBDevice device = fixture.Provider.Devices.Single();
        device.Submit([.. Enumerable.Repeat(ProviderFixture.COLOR, device.Leds.Count)]);
        fixture.Surface.Update();
        await fixture.WaitUntilAsync(() => fixture.HasReceived(device), "the colors are received");

        // Nothing is written after the restart, the heartbeat finds the lost session and the colors are applied again in the new one
        fixture.Sdk.IsRunning = false;
        fixture.Sdk.IsRunning = true;
        fixture.ClearReceived();

        await fixture.WaitUntilAsync(() => fixture.HasReceived(device), "the colors are received again");
        Assert.AreEqual(ProviderState.Ready, fixture.Provider.State);
    }

    [TestMethod]
    public async Task TheKeysOfAKeyboardAreWritten()
    {
        await using AsusFixture fixture = new();
        fixture.Sdk.AddDevice(AsusDeviceType.KEYBOARD_RGB, "Keyboard", 10, (ushort)AsusLedId.KEY_ESCAPE, (ushort)AsusLedId.KEY_A);
        await fixture.Surface.AddProviderAsync(fixture.Provider);

        IRGBDevice keyboard = fixture.Provider.Devices.Single(x => x.DeviceInfo.DeviceType == RGBDeviceType.Keyboard);
        CollectionAssert.AreEquivalent(new[] { LedId.Keyboard_Escape, LedId.Keyboard_A }, keyboard.Leds.Select(x => x.Id).ToArray());

        keyboard.Submit([.. Enumerable.Repeat(ProviderFixture.COLOR, keyboard.Leds.Count)]);
        fixture.Surface.Update();

        // Only the keys are written, the lights of the keyboard are not used
        await fixture.WaitUntilAsync(() => fixture.Sdk.CountShown("Keyboard", ProviderFixture.COLOR) == 2, "the keys are written");
    }

    [TestMethod]
    public void ADeviceKeepsTheCollectionItIsFrom()
    {
        using FakeAuraSdk fake = new();
        fake.AddDevice(AsusDeviceType.MB_RGB, "Mainboard", 5);
        IAuraSyncDeviceCollection devices = _AuraSdk.Create().Enumerate(0);

        AsusDeviceDescriptor descriptor = Describe(AsusSdkDevice.Read(devices, 0)).Single();

        Assert.AreSame(devices, descriptor.Devices);
    }

    [TestMethod]
    public async Task WithoutTheAuraServiceTheProviderIsUnavailable()
    {
        await using AsusFixture fixture = new();
        fixture.Sdk.IsRunning = false;

        ProviderStartResult result = await fixture.Provider.StartAsync();

        Assert.AreEqual(ProviderState.Unavailable, result.State);
        ProviderProblem problem = result.Problems.Single();
        Assert.AreEqual(ProviderProblemKind.ServiceUnavailable, problem.Kind);
        Assert.IsInstanceOfType<COMException>(problem.Exception?.InnerException);
    }

    [TestMethod]
    public async Task TheSdkIsOnlyUsedFromTheMultithreadedApartment()
    {
        await using AsusFixture fixture = new();

        // A UI-thread starts the provider and hands the control over
        RunInSta(() =>
        {
            fixture.Surface.AddProviderAsync(fixture.Provider).GetAwaiter().GetResult();
            fixture.Provider.ReleaseControlAsync().GetAwaiter().GetResult();
            fixture.Provider.ResumeControlAsync().GetAwaiter().GetResult();
        });

        IRGBDevice device = fixture.Provider.Devices.Single();
        device.Submit([.. Enumerable.Repeat(ProviderFixture.COLOR, device.Leds.Count)]);
        fixture.Surface.Update();
        await fixture.WaitUntilAsync(() => fixture.HasReceived(device), "the colors are received");

        RunInSta(() => fixture.Provider.StopAsync().GetAwaiter().GetResult());

        Assert.AreEqual(0, fixture.Sdk.ForeignApartmentCalls);
    }

    #endregion
}
