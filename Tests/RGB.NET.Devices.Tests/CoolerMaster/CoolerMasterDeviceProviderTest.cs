using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.CoolerMaster;
using RGB.NET.Devices.CoolerMaster.Native;
using RGB.NET.Devices.Tests.Contract;

namespace RGB.NET.Devices.Tests.CoolerMaster;

[TestClass]
public class CoolerMasterDeviceProviderTest
{
    #region Helper

    private static readonly CoolerMasterPhysicalKeyboardLayout[] LAYOUTS = [CoolerMasterPhysicalKeyboardLayout.US, CoolerMasterPhysicalKeyboardLayout.EU, CoolerMasterPhysicalKeyboardLayout.JP];

    private static CoolerMasterDeviceDescriptor Describe(CoolerMasterDevicesIndexes deviceIndex, CoolerMasterPhysicalKeyboardLayout layout = CoolerMasterPhysicalKeyboardLayout.UNINIT)
        => CoolerMasterDeviceDescriptor.Describe("CoolerMaster", deviceIndex, layout) ?? throw new AssertFailedException($"{deviceIndex} is not supported.");

    #endregion

    #region Tests

    [TestMethod]
    public void TheIndexIsTheKey()
    {
        CoolerMasterDeviceDescriptor descriptor = Describe(CoolerMasterDevicesIndexes.CK550, CoolerMasterPhysicalKeyboardLayout.EU);

        Assert.AreEqual(new DeviceId("CoolerMaster", "model:CK550"), descriptor.Id);
        Assert.AreEqual((RGBDeviceType.Keyboard, "Cooler Master", "CK550"), (descriptor.DeviceType, descriptor.Manufacturer, descriptor.Model));
        Assert.AreEqual((CoolerMasterDevicesIndexes.CK550, CoolerMasterPhysicalKeyboardLayout.EU), (descriptor.DeviceIndex, descriptor.PhysicalLayout));
    }

    [TestMethod]
    public void EveryIndexButTheDefaultIsSupported()
    {
        CollectionAssert.AreEqual(Enum.GetValues<CoolerMasterDevicesIndexes>().Where(x => x != CoolerMasterDevicesIndexes.Default).ToArray(),
                                  CoolerMasterDeviceDescriptor.SupportedDevices.ToArray());

        Assert.IsNull(CoolerMasterDeviceDescriptor.Describe("CoolerMaster", CoolerMasterDevicesIndexes.Default, CoolerMasterPhysicalKeyboardLayout.US));
        Assert.AreEqual(RGBDeviceType.None, CoolerMasterDeviceDescriptor.GetDeviceType(CoolerMasterDevicesIndexes.Default));
    }

    [TestMethod]
    public void EverySupportedDeviceHasAMapping()
    {
        foreach (CoolerMasterDevicesIndexes deviceIndex in CoolerMasterDeviceDescriptor.SupportedDevices)
        {
            RGBDeviceType deviceType = CoolerMasterDeviceDescriptor.GetDeviceType(deviceIndex);
            Assert.IsTrue(deviceType is RGBDeviceType.Keyboard or RGBDeviceType.Mouse, $"{deviceIndex} has the type {deviceType}.");

            // Every keyboard has at least the US and EU layout
            CoolerMasterPhysicalKeyboardLayout[] layouts = deviceType == RGBDeviceType.Keyboard ? [CoolerMasterPhysicalKeyboardLayout.US, CoolerMasterPhysicalKeyboardLayout.EU] : [CoolerMasterPhysicalKeyboardLayout.UNINIT];
            foreach (CoolerMasterPhysicalKeyboardLayout layout in layouts)
            {
                CoolerMasterDeviceDescriptor descriptor = Describe(deviceIndex, layout);

                Assert.IsNotNull(descriptor.LedMapping, $"{deviceIndex} has no mapping for {layout}.");
                Assert.IsTrue(descriptor.LedMapping.IsFrozen);
                Assert.IsNotNull(descriptor.LedSignature);
            }
        }
    }

    [TestMethod]
    public void EveryLedIsInTheColorMatrix()
    {
        foreach (CoolerMasterDevicesIndexes deviceIndex in CoolerMasterDeviceDescriptor.SupportedDevices)
            foreach (CoolerMasterPhysicalKeyboardLayout layout in LAYOUTS)
            {
                LedMapping<(int row, int column)> mapping = Describe(deviceIndex, layout).LedMapping;
                if (mapping == null) continue;

                foreach ((LedId ledId, (int row, int column)) in mapping)
                    Assert.IsGreaterThanOrEqualTo(0, _CoolerMasterColorMatrix.GetIndex(row, column), $"{ledId} of {deviceIndex} ({layout}) is at ({row}, {column}).");
            }
    }

    [TestMethod]
    public void EveryEUKeyboardHasTheISOKeys()
    {
        foreach (CoolerMasterDevicesIndexes deviceIndex in CoolerMasterDeviceDescriptor.SupportedDevices.Where(x => CoolerMasterDeviceDescriptor.GetDeviceType(x) == RGBDeviceType.Keyboard))
        {
            LedMapping<(int row, int column)> mapping = Describe(deviceIndex, CoolerMasterPhysicalKeyboardLayout.EU).LedMapping!;

            foreach (LedId ledId in (LedId[])[LedId.Keyboard_Enter, LedId.Keyboard_NonUsTilde, LedId.Keyboard_NonUsBackslash])
                Assert.Contains(ledId, mapping.LedIds, $"{deviceIndex} has no {ledId}.");
        }
    }

    [TestMethod]
    public void TheRightShiftOfTheSK621HasItsOwnKey()
    {
        foreach (CoolerMasterPhysicalKeyboardLayout layout in (CoolerMasterPhysicalKeyboardLayout[])[CoolerMasterPhysicalKeyboardLayout.US, CoolerMasterPhysicalKeyboardLayout.EU])
        {
            LedMapping<(int row, int column)> mapping = Describe(CoolerMasterDevicesIndexes.SK621, layout).LedMapping!;

            Assert.AreEqual((4, 12), mapping[LedId.Keyboard_RightShift]);
            Assert.AreEqual((4, 2), mapping[LedId.Keyboard_Z]);
        }
    }

    [TestMethod]
    public void AMissingLayoutHasNoMapping()
    {
        CoolerMasterDeviceDescriptor jp = Describe(CoolerMasterDevicesIndexes.MasterKeys_L, CoolerMasterPhysicalKeyboardLayout.JP);
        CoolerMasterDeviceDescriptor uninitialized = Describe(CoolerMasterDevicesIndexes.CK550);

        Assert.IsNull(jp.LedMapping);
        Assert.IsNull(jp.LedSignature);
        Assert.IsNull(uninitialized.LedMapping);
        Assert.IsNull(uninitialized.LedSignature);
    }

    [TestMethod]
    public void AnotherLayoutHasAnotherSignature()
    {
        CoolerMasterDeviceDescriptor us = Describe(CoolerMasterDevicesIndexes.CK550, CoolerMasterPhysicalKeyboardLayout.US);
        CoolerMasterDeviceDescriptor usAgain = Describe(CoolerMasterDevicesIndexes.CK550, CoolerMasterPhysicalKeyboardLayout.US);
        CoolerMasterDeviceDescriptor eu = Describe(CoolerMasterDevicesIndexes.CK550, CoolerMasterPhysicalKeyboardLayout.EU);

        Assert.AreEqual(us.LedSignature, usAgain.LedSignature);
        Assert.AreNotEqual(us.LedSignature, eu.LedSignature);
    }

    [TestMethod]
    public void KeyboardsSharingATableShareTheMapping()
    {
        Assert.AreSame(Describe(CoolerMasterDevicesIndexes.CK372, CoolerMasterPhysicalKeyboardLayout.US).LedMapping,
                       Describe(CoolerMasterDevicesIndexes.CK550, CoolerMasterPhysicalKeyboardLayout.US).LedMapping);
        Assert.AreSame(Describe(CoolerMasterDevicesIndexes.MM520).LedMapping, Describe(CoolerMasterDevicesIndexes.MM530).LedMapping);
    }

    [TestMethod]
    public void MiceIgnoreTheLayout()
    {
        CoolerMasterDeviceDescriptor descriptor = Describe(CoolerMasterDevicesIndexes.MM830, CoolerMasterPhysicalKeyboardLayout.JP);

        Assert.AreEqual(RGBDeviceType.Mouse, descriptor.DeviceType);
        Assert.AreEqual(10, descriptor.LedMapping!.Count);
    }

    [TestMethod]
    [DataRow(0, 0, 0)]
    [DataRow(0, 23, 23)]
    [DataRow(1, 0, 24)]
    [DataRow(7, 23, 191)]
    [DataRow(8, 0, -1)]
    [DataRow(0, 24, -1)]
    [DataRow(-1, 0, -1)]
    [DataRow(0, -1, -1)]
    public void TheKeyIsTheIndexInTheColorMatrix(int row, int column, int expected)
        => Assert.AreEqual(expected, _CoolerMasterColorMatrix.GetIndex(row, column));

    [TestMethod]
    public void TheColorMatrixHasTheLayoutOfTheSdk()
    {
        Assert.AreEqual(3, Unsafe.SizeOf<_CoolerMasterKeyColor>());
        Assert.AreEqual(8 * 24 * 3, Unsafe.SizeOf<_CoolerMasterColorMatrix>());
    }

    [TestMethod]
    [DataRow(CoolerMasterPhysicalKeyboardLayout.US, KeyboardLayoutType.ANSI)]
    [DataRow(CoolerMasterPhysicalKeyboardLayout.EU, KeyboardLayoutType.ISO)]
    [DataRow(CoolerMasterPhysicalKeyboardLayout.JP, KeyboardLayoutType.JIS)]
    [DataRow(CoolerMasterPhysicalKeyboardLayout.UNINIT, KeyboardLayoutType.Unknown)]
    public void KeyboardLayoutsAreMapped(CoolerMasterPhysicalKeyboardLayout layout, KeyboardLayoutType expected)
        => Assert.AreEqual(expected, CoolerMasterKeyboardRGBDeviceInfo.GetLayoutType(layout));

    [TestMethod]
    public void TheDeviceInfoDescribesTheDevice()
    {
        CoolerMasterKeyboardRGBDeviceInfo info = new(Describe(CoolerMasterDevicesIndexes.SK630, CoolerMasterPhysicalKeyboardLayout.JP), "Cooler Master SK630");

        Assert.AreEqual((RGBDeviceType.Keyboard, "Cooler Master SK630", "Cooler Master", "SK630", CoolerMasterDevicesIndexes.SK630),
                        (info.DeviceType, info.DeviceName, info.Manufacturer, info.Model, info.DeviceIndex));
        Assert.AreEqual((CoolerMasterPhysicalKeyboardLayout.JP, KeyboardLayoutType.JIS), (info.PhysicalLayout, info.Layout));
    }

    [TestMethod]
    public void TheProviderStartsStopped()
    {
        using CoolerMasterDeviceProvider provider = new();

        Assert.AreEqual("CoolerMaster", provider.Name);
        Assert.AreEqual(ProviderState.Stopped, provider.State);
        Assert.IsTrue(provider.SupportsControlHandoff);
    }

    [TestMethod]
    public async Task TheControlIsHandedBackAndTakenAgain()
    {
        await using CoolerMasterFixture fixture = new();
        await fixture.Surface.AddProviderAsync(fixture.Provider);
        IRGBDevice device = fixture.Provider.Devices.Single();
        Assert.IsTrue(fixture.Sdk.IsControlled(CoolerMasterFixture.KEYBOARD));

        await fixture.Provider.ReleaseControlAsync();
        Assert.IsFalse(fixture.Sdk.IsControlled(CoolerMasterFixture.KEYBOARD));

        // Nothing is written while the device shows its own effect
        device.Submit([.. Enumerable.Repeat(ProviderFixture.COLOR, device.Leds.Count)]);
        fixture.Surface.Update();

        await fixture.Provider.ResumeControlAsync();
        Assert.IsTrue(fixture.Sdk.IsControlled(CoolerMasterFixture.KEYBOARD));
        await fixture.WaitUntilAsync(() => fixture.HasReceived(device), "the colors are received");
        Assert.AreEqual(0, fixture.Sdk.UncontrolledWrites);
    }

    [TestMethod]
    public async Task TheMouseIsLoadedNextToTheKeyboard()
    {
        await using CoolerMasterFixture fixture = new();
        fixture.Sdk.Plug(CoolerMasterDevicesIndexes.MM830);

        await fixture.Surface.AddProviderAsync(fixture.Provider);

        IRGBDevice mouse = fixture.Provider.Devices.Single(x => x.DeviceInfo.DeviceType == RGBDeviceType.Mouse);
        Assert.AreEqual(10, mouse.Leds.Count);
        Assert.AreEqual(KeyboardLayoutType.ANSI, ((CoolerMasterKeyboardRGBDeviceInfo)fixture.Provider.Devices.Single(x => x.DeviceInfo.DeviceType == RGBDeviceType.Keyboard).DeviceInfo).Layout);

        mouse.Submit([.. Enumerable.Repeat(ProviderFixture.COLOR, mouse.Leds.Count)]);
        fixture.Surface.Update();
        await fixture.WaitUntilAsync(() => fixture.Sdk.CountColor(CoolerMasterDevicesIndexes.MM830, ProviderFixture.COLOR) == mouse.Leds.Count, "the colors are received");
    }

    [TestMethod]
    public async Task AnSdkWithoutVersionIsntUsed()
    {
        await using CoolerMasterFixture fixture = new();
        fixture.Sdk.Version = 0;

        ProviderStartResult result = await fixture.Provider.StartAsync();

        Assert.AreEqual(ProviderState.Unavailable, result.State);
        Assert.IsFalse(fixture.Sdk.IsControlled(CoolerMasterFixture.KEYBOARD));
    }

    #endregion
}
