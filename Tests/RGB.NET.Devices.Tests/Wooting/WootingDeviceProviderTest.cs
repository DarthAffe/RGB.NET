using System;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.Tests.Contract;
using RGB.NET.Devices.Wooting;
using RGB.NET.Devices.Wooting.Native;

namespace RGB.NET.Devices.Tests.Wooting;

[TestClass]
public class WootingDeviceProviderTest
{
    #region Helper

    private static WootingSdkDevice Device(byte index, string model = "Wooting Two HE", WootingDeviceType type = WootingDeviceType.Keyboard, WootingLayoutType layout = WootingLayoutType.ISO)
        => new(index, model, type, layout, true);

    private static ImmutableArray<WootingNativeDeviceDescriptor> Describe(params WootingSdkDevice[] devices) => WootingNativeDeviceDescriptor.Describe("Wooting", devices, 1);

    private static unsafe WootingSdkDevice FromNative(byte connected, byte ledIndexMax, string model = "Wooting 60HE")
    {
        byte[] modelBytes = model == null ? null : [.. System.Text.Encoding.UTF8.GetBytes(model), 0];
        fixed (byte* modelPtr = modelBytes)
        {
            _WootingDeviceInfo info = new()
                                      {
                                          connected = connected,
                                          model = modelPtr,
                                          ledIndexMax = ledIndexMax,
                                          deviceType = WootingDeviceType.KeyboardSixtyPercent,
                                          v2Interface = 1,
                                          layout = WootingLayoutType.ANSI
                                      };

            return WootingSdkDevice.From(3, &info);
        }
    }

    #endregion

    #region Tests

    [TestMethod]
    public void ControlCharactersAreNoPartOfTheKey()
        => CollectionAssert.AreEqual(new[] { "model:Wooting 60HE/0", "model:Wooting 60HE/1" }, Describe(Device(0, "Wooting 60HE"), Device(1, "Wooting\u0001 60HE")).Select(x => x.Id.HardwareKey).ToArray());

    [TestMethod]
    public void EveryDeviceTypeHasAFrozenMapping()
    {
        foreach (WootingDeviceType deviceType in Enum.GetValues<WootingDeviceType>())
        {
            LedMapping<(int row, int column)> mapping = WootingLedMappings.Get(deviceType);

            Assert.IsNotNull(mapping, $"{deviceType} has no mapping.");
            Assert.IsTrue(mapping.IsFrozen);
            Assert.IsGreaterThan(0, mapping.Count);

            foreach ((LedId ledId, (int row, int column)) in mapping)
                Assert.IsGreaterThanOrEqualTo(0, WootingLedMappings.GetIndex(row, column), $"{ledId} of {deviceType} is at ({row}, {column}).");
        }
    }

    [TestMethod]
    [DataRow(0, 0, 0)]
    [DataRow(0, 20, 20)]
    [DataRow(1, 0, 21)]
    [DataRow(5, 20, 125)]
    [DataRow(6, 0, -1)]
    [DataRow(0, 21, -1)]
    [DataRow(-1, 0, -1)]
    [DataRow(0, -1, -1)]
    public void TheKeyIsTheIndexInTheColorMatrix(int row, int column, int expected)
        => Assert.AreEqual(expected, WootingLedMappings.GetIndex(row, column));

    [TestMethod]
    public unsafe void TheDeviceInfoHasTheLayoutOfTheSdk()
    {
        _WootingDeviceInfo info = default;
        byte* start = (byte*)&info;
        int pointerSize = sizeof(nint);

        // Bools are one byte, enums four, like WOOTING_USB_META in C
        Assert.AreEqual(pointerSize, (int)((byte*)&info.model - start));
        Assert.AreEqual(pointerSize * 2, (int)(&info.maxRows - start));
        Assert.AreEqual((pointerSize * 2) + 2, (int)(&info.ledIndexMax - start));
        Assert.AreEqual((pointerSize * 2) + 4, (int)((byte*)&info.deviceType - start));
        Assert.AreEqual((pointerSize * 2) + 8, (int)(&info.v2Interface - start));
        Assert.AreEqual((pointerSize * 2) + 12, (int)((byte*)&info.layout - start));
        Assert.AreEqual((pointerSize * 2) + 16, (int)(&info.usesSmallPackets - start));
        Assert.AreEqual((pointerSize * 2) + 17, (int)(&info.usesMultiReport - start));
        Assert.AreEqual(pointerSize == 8 ? 40 : 28, Unsafe.SizeOf<_WootingDeviceInfo>());
    }

    [TestMethod]
    public void TheNativeDeviceInfoIsRead()
    {
        WootingSdkDevice device = FromNative(1, 80);

        Assert.AreEqual(new WootingSdkDevice(3, "Wooting 60HE", WootingDeviceType.KeyboardSixtyPercent, WootingLayoutType.ANSI, true), device);
    }

    [TestMethod]
    public void DevicesWithoutRgbAreSkipped()
    {
        Assert.IsNull(FromNative(1, 0));
        Assert.IsNull(FromNative(0, 80));
        unsafe
        {
            Assert.IsNull(WootingSdkDevice.From(0, null));
        }

        Assert.AreEqual(string.Empty, FromNative(1, 80, null)!.Model);
    }

    [TestMethod]
    public void TheModelAndTheOrderAreTheKey()
    {
        WootingNativeDeviceDescriptor[] descriptors = [.. Describe(Device(0), Device(1, "Wooting 60HE", WootingDeviceType.KeyboardSixtyPercent), Device(2))];

        CollectionAssert.AreEqual(new[] { "model:Wooting Two HE/0", "model:Wooting 60HE/0", "model:Wooting Two HE/1" }, descriptors.Select(x => x.Id.HardwareKey).ToArray());
        CollectionAssert.AreEqual(new byte[] { 0, 1, 2 }, descriptors.Select(x => x.DeviceIndex).ToArray());
        Assert.IsTrue(descriptors.All(x => x.Id.Provider == "Wooting"));

        WootingNativeDeviceDescriptor descriptor = descriptors[0];
        Assert.AreEqual((RGBDeviceType.Keyboard, "Wooting", "Wooting Two HE"), (descriptor.DeviceType, descriptor.Manufacturer, descriptor.Model));
        Assert.AreEqual((WootingDeviceType.Keyboard, WootingLayoutType.ISO), (descriptor.WootingDeviceType, descriptor.PhysicalLayout));
    }

    [TestMethod]
    public void TheSignatureFollowsTheDeviceType()
    {
        WootingNativeDeviceDescriptor[] descriptors = [.. Describe(Device(0), Device(1, layout: WootingLayoutType.ANSI), Device(2, type: WootingDeviceType.KeyboardTKL))];

        Assert.IsNotNull(descriptors[0].LedSignature);
        Assert.AreEqual(descriptors[0].LedSignature, descriptors[1].LedSignature);
        Assert.AreNotEqual(descriptors[0].LedSignature, descriptors[2].LedSignature);
        Assert.AreSame(descriptors[0].LedMapping, descriptors[1].LedMapping);
    }

    [TestMethod]
    public void TheKeypadIsAKeypad()
    {
        WootingNativeDeviceDescriptor descriptor = Describe(Device(0, "Wooting UwU RGB", WootingDeviceType.Keypad3Keys)).Single();

        Assert.AreEqual(RGBDeviceType.Keypad, descriptor.DeviceType);
        Assert.AreEqual(17, descriptor.LedMapping!.Count);
    }

    [TestMethod]
    public void UnknownDeviceTypesHaveNoMapping()
    {
        WootingNativeDeviceDescriptor descriptor = Describe(Device(0, "Wooting Future", (WootingDeviceType)42)).Single();

        // They are still found, creating them reports that they are not supported
        Assert.AreEqual(RGBDeviceType.Keyboard, descriptor.DeviceType);
        Assert.IsNull(descriptor.LedMapping);
        Assert.IsNull(descriptor.LedSignature);
    }

    [TestMethod]
    [DataRow("Wooting Two HE", "Two HE")]
    [DataRow("Wooting 60HE", "60HE")]
    [DataRow("Wooting", "Wooting")]
    [DataRow("Two HE", "Two HE")]
    public void TheNameDoesNotRepeatTheManufacturer(string model, string expected)
        => Assert.AreEqual(expected, Describe(Device(0, model)).Single().GetShortModel());

    [TestMethod]
    [DataRow(WootingLayoutType.ANSI, KeyboardLayoutType.ANSI)]
    [DataRow(WootingLayoutType.ISO, KeyboardLayoutType.ISO)]
    [DataRow(WootingLayoutType.JIS, KeyboardLayoutType.JIS)]
    [DataRow(WootingLayoutType.ANSI_SPLIT_SPACEBAR, KeyboardLayoutType.ANSI)]
    [DataRow(WootingLayoutType.ISO_SPLIT_SPACEBAR, KeyboardLayoutType.ISO)]
    [DataRow(WootingLayoutType.Unknown, KeyboardLayoutType.Unknown)]
    [DataRow((WootingLayoutType)42, KeyboardLayoutType.Unknown)]
    public void KeyboardLayoutsAreMapped(WootingLayoutType layout, KeyboardLayoutType expected)
        => Assert.AreEqual(expected, WootingKeyboardRGBDeviceInfo.GetLayoutType(layout));

    [TestMethod]
    public void TheDeviceInfoDescribesTheDevice()
    {
        WootingNativeDeviceDescriptor descriptor = Describe(Device(0, layout: WootingLayoutType.ISO_SPLIT_SPACEBAR)).Single();
        WootingKeyboardRGBDeviceInfo info = new(descriptor, "Wooting Two HE");

        Assert.AreEqual((RGBDeviceType.Keyboard, "Wooting Two HE", "Wooting", "Wooting Two HE", WootingDeviceType.Keyboard),
                        (info.DeviceType, info.DeviceName, info.Manufacturer, info.Model, info.WootingDeviceType));
        Assert.AreEqual((WootingLayoutType.ISO_SPLIT_SPACEBAR, KeyboardLayoutType.ISO), (info.PhysicalLayout, info.Layout));
        Assert.IsNull(info.SerialNumber);
    }

    [TestMethod]
    public void TheProviderStartsStopped()
    {
        using WootingDeviceProvider provider = new();

        Assert.AreEqual("Wooting", provider.Name);
        Assert.AreEqual(ProviderState.Stopped, provider.State);
        Assert.IsTrue(provider.SupportsControlHandoff);
    }

    [TestMethod]
    public async Task AnotherKeyboardKeepsWorkingWhenOneIsUnplugged()
    {
        const string SECOND_ID = "KB2";

        await using WootingFixture fixture = new();
        fixture.Sdk.Plug(SECOND_ID, "Wooting 60HE", WootingDeviceType.KeyboardSixtyPercent, WootingLayoutType.ANSI);
        await fixture.Surface.AddProviderAsync(fixture.Provider);
        IRGBDevice first = fixture.Provider.Devices.Single(x => x.DeviceInfo.Model == "Wooting Two HE");
        IRGBDevice second = fixture.Provider.Devices.Single(x => x.DeviceInfo.Model == "Wooting 60HE");

        ConcurrentQueue<DeviceConnectionState> secondStates = new();
        second.ConnectionChanged += (_, args) => secondStates.Enqueue(args.NewState);

        // The failed write to the first one closes both in the SDK
        fixture.Sdk.Unplug(WootingFixture.DEVICE_ID);
        first.Submit([.. Enumerable.Repeat(ProviderFixture.COLOR, first.Leds.Count)]);
        fixture.Surface.Update();
        await fixture.WaitUntilAsync(() => first.ConnectionState == DeviceConnectionState.Disconnected, "the first keyboard is disconnected");

        // The second one moved to the index of the first
        Color color = Color.FromRgb(0, 255, 0);
        second.Submit([.. Enumerable.Repeat(color, second.Leds.Count)]);
        fixture.Surface.Update();
        await fixture.WaitUntilAsync(() => fixture.HasShown(SECOND_ID, second, color), "the second keyboard is written");

        Assert.AreEqual(ProviderState.Ready, fixture.Provider.State);
        Assert.IsEmpty(secondStates);
    }

    [TestMethod]
    public async Task TheActiveProfileIsRead()
    {
        await using WootingFixture fixture = new();
        fixture.Sdk.SetProfile(WootingFixture.DEVICE_ID, 2, true);
        fixture.Sdk.Plug("KB2", "Wooting 60HE", WootingDeviceType.KeyboardSixtyPercent, WootingLayoutType.ANSI);
        fixture.Sdk.SetProfile("KB2", 3, false);
        await fixture.Surface.AddProviderAsync(fixture.Provider);

        WootingRGBDevice first = (WootingRGBDevice)fixture.Provider.Devices.Single(x => x.DeviceInfo.Model == "Wooting Two HE");
        WootingRGBDevice second = (WootingRGBDevice)fixture.Provider.Devices.Single(x => x.DeviceInfo.Model == "Wooting 60HE");

        // The v2 interface has it one byte later
        Assert.IsTrue(first.TryGetActiveProfile(out int profile));
        Assert.AreEqual(2, profile);
        Assert.IsTrue(second.TryGetActiveProfile(out profile));
        Assert.AreEqual(3, profile);

        fixture.Sdk.Unplug(WootingFixture.DEVICE_ID);
        first.Submit([.. Enumerable.Repeat(ProviderFixture.COLOR, first.Leds.Count)]);
        fixture.Surface.Update();
        await fixture.WaitUntilAsync(() => first.ConnectionState == DeviceConnectionState.Disconnected, "the first keyboard is disconnected");

        Assert.IsFalse(first.TryGetActiveProfile(out profile));
        Assert.AreEqual(-1, profile);
    }

    [TestMethod]
    public async Task AnIndexTheSessionDoesNotKnowIsNeverWritten()
    {
        await using WootingFixture fixture = new();
        await fixture.Surface.AddProviderAsync(fixture.Provider);
        IRGBDevice device = fixture.Provider.Devices.Single();
        device.Submit([.. Enumerable.Repeat(ProviderFixture.COLOR, device.Leds.Count)]);
        fixture.Surface.Update();
        await fixture.WaitUntilAsync(() => fixture.HasReceived(device), "the colors are received");

        // Like a queue of a device described in an older session, the SDK would keep the keyboard of the last write selected
        _WootingSDK sdk = (_WootingSDK)typeof(WootingDeviceProvider).GetField("_sdk", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(fixture.Provider)!;
        sdk.GetDevices(out int session);
        Assert.IsFalse(sdk.Write(1, session, new byte[_WootingSDK.COLOR_BUFFER_SIZE]));

        Assert.IsTrue(fixture.HasReceived(device));
    }

    [TestMethod]
    public async Task AFailedProfileReadIsLikeAFailedWrite()
    {
        const string SECOND_ID = "KB2";

        await using WootingFixture fixture = new();
        fixture.Sdk.Plug(SECOND_ID, "Wooting 60HE", WootingDeviceType.KeyboardSixtyPercent, WootingLayoutType.ANSI);
        await fixture.Surface.AddProviderAsync(fixture.Provider);
        WootingRGBDevice first = (WootingRGBDevice)fixture.Provider.Devices.Single(x => x.DeviceInfo.Model == "Wooting Two HE");
        IRGBDevice second = fixture.Provider.Devices.Single(x => x.DeviceInfo.Model == "Wooting 60HE");

        // The failed read closes both in the SDK, they are looked for again right away and not only with the next poll
        fixture.Sdk.Unplug(WootingFixture.DEVICE_ID);
        Assert.IsFalse(first.TryGetActiveProfile(out _));
        for (int i = 0; (i < 500) && (first.ConnectionState != DeviceConnectionState.Disconnected); i++)
            await Task.Delay(10);

        Assert.AreEqual(DeviceConnectionState.Disconnected, first.ConnectionState);

        // The second one moved to the index of the first
        Color color = Color.FromRgb(0, 255, 0);
        second.Submit([.. Enumerable.Repeat(color, second.Leds.Count)]);
        fixture.Surface.Update();
        await fixture.WaitUntilAsync(() => fixture.HasShown(SECOND_ID, second, color), "the second keyboard is written");
    }

    [TestMethod]
    public async Task TheKeyboardShowsItsOwnColorsWhileTheControlIsReleased()
    {
        await using WootingFixture fixture = new();
        await fixture.Surface.AddProviderAsync(fixture.Provider);
        IRGBDevice device = fixture.Provider.Devices.Single();
        device.Submit([.. Enumerable.Repeat(ProviderFixture.COLOR, device.Leds.Count)]);
        fixture.Surface.Update();
        await fixture.WaitUntilAsync(() => fixture.HasReceived(device), "the colors are received");

        await fixture.Provider.ReleaseControlAsync();
        Assert.IsTrue(fixture.Sdk.IsReset(WootingFixture.DEVICE_ID));

        await fixture.Provider.ResumeControlAsync();
        fixture.Surface.Update();
        await fixture.WaitUntilAsync(() => !fixture.Sdk.IsReset(WootingFixture.DEVICE_ID), "the keyboard is written again");
    }

    [TestMethod]
    public async Task AReleasedKeyboardIsLeftToTheOtherApplication()
    {
        await using WootingFixture fixture = new();
        await fixture.Surface.AddProviderAsync(fixture.Provider);
        IRGBDevice device = fixture.Provider.Devices.Single();

        await fixture.Provider.ReleaseControlAsync();
        fixture.Sdk.WriteFromOutside(WootingFixture.DEVICE_ID);

        // Opening it again would initialize its colors
        fixture.RaiseDevicesChanged();
        for (int i = 0; i < 20; i++)
        {
            fixture.Advance();
            await Task.Delay(5);
        }

        Assert.IsFalse(fixture.Sdk.IsOpen);
        Assert.AreEqual(DeviceConnectionState.Suspended, device.ConnectionState);

        await fixture.Provider.StopAsync();
        Assert.IsFalse(fixture.Sdk.IsReset(WootingFixture.DEVICE_ID));
    }

    [TestMethod]
    public async Task KeyboardsAreLookedForAgainWhenTheControlIsResumed()
    {
        const string SECOND_ID = "KB2";

        await using WootingFixture fixture = new();
        await fixture.Surface.AddProviderAsync(fixture.Provider);
        IRGBDevice first = fixture.Provider.Devices.Single();

        await fixture.Provider.ReleaseControlAsync();
        fixture.Sdk.Plug(SECOND_ID, "Wooting 60HE", WootingDeviceType.KeyboardSixtyPercent, WootingLayoutType.ANSI);
        await fixture.Provider.ResumeControlAsync();

        await fixture.WaitUntilAsync(() => fixture.Provider.Devices.Length == 2, "the second keyboard is found");
        Assert.AreSame(first, fixture.Provider.Devices.Single(x => x.DeviceInfo.Model == "Wooting Two HE"));

        first.Submit([.. Enumerable.Repeat(ProviderFixture.COLOR, first.Leds.Count)]);
        fixture.Surface.Update();
        await fixture.WaitUntilAsync(() => fixture.HasReceived(first), "the first keyboard is written");
    }

    #endregion
}
