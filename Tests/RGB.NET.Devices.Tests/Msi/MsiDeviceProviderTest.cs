using System;
using System.Collections.Immutable;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.Msi;
using RGB.NET.Devices.Msi.Native;
using RGB.NET.Devices.Tests.Contract;

namespace RGB.NET.Devices.Tests.Msi;

[TestClass]
public class MsiDeviceProviderTest
{
    #region Helper

    private static MsiDeviceDescriptor[] Describe(params MsiSdkDevice[] devices) => [.. MsiDeviceDescriptor.Describe("Msi", devices)];

    private static unsafe ImmutableArray<string> Read(_SafeArray array) => _SafeArray.ReadStrings(&array);

    private static unsafe string[] ReadStrings(ushort features, params string[] strings)
    {
        nint[] items = [.. strings.Select(x => x == null ? 0 : Marshal.StringToBSTR(x))];
        try
        {
            fixed (nint* data = items)
                return [.. Read(new _SafeArray { cDims = 1, fFeatures = features, cbElements = (uint)sizeof(nint), pvData = data, rgsabound = new _SafeArrayBound { cElements = (uint)items.Length } })];
        }
        finally
        {
            foreach (nint item in items.Where(x => x != 0))
                Marshal.FreeBSTR(item);
        }
    }

    #endregion

    #region Tests

    [TestMethod]
    public void TheSdkTypeIsTheKey()
    {
        MsiDeviceDescriptor descriptor = Describe(new MsiSdkDevice("MSI_MB", 4)).Single();

        Assert.AreEqual(new DeviceId("Msi", "type:MSI_MB"), descriptor.Id);
        Assert.AreEqual("MSI_MB", descriptor.MsiDeviceType);
        Assert.AreEqual(4, descriptor.LedCount);
        Assert.AreEqual("MSI", descriptor.Manufacturer);
    }

    [TestMethod]
    [DataRow("MSI_MB", RGBDeviceType.Mainboard, "Motherboard", LedId.Mainboard1)]
    [DataRow("MSI_VGA", RGBDeviceType.GraphicsCard, "GraphicsCard", LedId.GraphicsCard1)]
    [DataRow("MSI_MOUSE", RGBDeviceType.Mouse, "Mouse", LedId.Mouse1)]
    public void DeviceTypesAreMapped(string msiDeviceType, RGBDeviceType expectedType, string expectedModel, LedId expectedFirstLed)
    {
        MsiDeviceDescriptor descriptor = Describe(new MsiSdkDevice(msiDeviceType, 2)).Single();

        Assert.AreEqual((expectedType, expectedModel, expectedFirstLed), (descriptor.DeviceType, descriptor.Model, descriptor.FirstLed));
    }

    [TestMethod]
    public void UnknownEmptyAndRepeatedDevicesAreSkipped()
    {
        MsiDeviceDescriptor[] descriptors = Describe(new MsiSdkDevice("MSI_KEYBOARD", 100), new MsiSdkDevice("MSI_VGA", 0), new MsiSdkDevice("MSI_MOUSE", -1),
                                                     new MsiSdkDevice("MSI_MB", 3), new MsiSdkDevice("MSI_MB", 5), new MsiSdkDevice("msi_mb", 2));

        Assert.AreEqual(("MSI_MB", 3), (descriptors.Single().MsiDeviceType, descriptors.Single().LedCount));
    }

    [TestMethod]
    public void TheSdkIndexIsTheOffsetToTheFirstLed()
    {
        MsiDeviceDescriptor descriptor = Describe(new MsiSdkDevice("MSI_MB", 4)).Single();

        Assert.IsTrue(descriptor.TryGetIndex(LedId.Mainboard1, out int first));
        Assert.AreEqual(0, first);
        Assert.IsTrue(descriptor.TryGetIndex(LedId.Mainboard4, out int last));
        Assert.AreEqual(3, last);

        Assert.IsFalse(descriptor.TryGetIndex(LedId.Mainboard5, out _));
        Assert.IsFalse(descriptor.TryGetIndex(LedId.Mouse1, out _));
        Assert.IsFalse(descriptor.TryGetIndex(LedId.Invalid, out _));
    }

    [TestMethod]
    public void AnotherLedCountHasAnotherSignature()
    {
        MsiDeviceDescriptor mainboard4 = Describe(new MsiSdkDevice("MSI_MB", 4)).Single();
        MsiDeviceDescriptor mainboard4Again = Describe(new MsiSdkDevice("MSI_MB", 4)).Single();
        MsiDeviceDescriptor mainboard5 = Describe(new MsiSdkDevice("MSI_MB", 5)).Single();

        Assert.IsNotNull(mainboard4.LedSignature);
        Assert.AreEqual(4, mainboard4.LedSignature.Value.Count);
        Assert.AreEqual(mainboard4.LedSignature, mainboard4Again.LedSignature);
        Assert.AreNotEqual(mainboard4.LedSignature, mainboard5.LedSignature);
    }

    [TestMethod]
    public void TheDeviceInfoDescribesTheDevice()
    {
        MsiRGBDeviceInfo info = new(Describe(new MsiSdkDevice("MSI_VGA", 2)).Single(), "MSI GraphicsCard");

        Assert.AreEqual((RGBDeviceType.GraphicsCard, "MSI_VGA", "MSI GraphicsCard", "MSI", "GraphicsCard", 2),
                        (info.DeviceType, info.MsiDeviceType, info.DeviceName, info.Manufacturer, info.Model, info.LedCount));
    }

    [TestMethod]
    public void TheLedCountsAreParsed()
    {
        MsiSdkDevice[] devices = [.. MsiSdkDevice.From(["MSI_MB", "MSI_VGA", "MSI_MOUSE"], ["12", "two"])];

        CollectionAssert.AreEqual(new[] { new MsiSdkDevice("MSI_MB", 12), new MsiSdkDevice("MSI_VGA", 0) }, devices);
    }

    [TestMethod]
    public void TheStringsOfAnArrayAreRead()
        => CollectionAssert.AreEqual(new[] { "MSI_MB", "", "MSI_VGA" }, ReadStrings(_SafeArray.FADF_BSTR | 0x0080, "MSI_MB", null, "MSI_VGA"));

    [TestMethod]
    public unsafe void OnlyArraysOfStringsAreRead()
    {
        Assert.IsEmpty(_SafeArray.ReadStrings(null));
        Assert.ThrowsExactly<InvalidOperationException>(() => ReadStrings(0, "1"));

        Assert.ThrowsExactly<InvalidOperationException>(() => Read(new _SafeArray { cDims = 2, fFeatures = _SafeArray.FADF_BSTR }));
    }

    [TestMethod]
    public void TheSafeArrayHasTheLayoutOfOle()
        => Assert.AreEqual(Environment.Is64BitProcess ? 32 : 24, Unsafe.SizeOf<_SafeArray>());

    [TestMethod]
    [DataRow(_MsiSDK.MLAPI_OK, UpdateResult.Ok)]
    [DataRow(_MsiSDK.MLAPI_NOT_INITIALIZED, UpdateResult.SessionLost)]
    [DataRow(_MsiSDK.MLAPI_ERROR, UpdateResult.Retry)]
    [DataRow(_MsiSDK.MLAPI_TIMEOUT, UpdateResult.Retry)]
    [DataRow(_MsiSDK.MLAPI_DEVICE_NOT_FOUND, UpdateResult.Retry)]
    [DataRow(_MsiSDK.MLAPI_INVALID_ARGUMENT, UpdateResult.Retry)]
    public void WriteErrorsAreMapped(int errorCode, UpdateResult expected)
        => Assert.AreEqual(expected, MsiUpdateQueue.GetResult(errorCode));

    [TestMethod]
    public void TheExceptionContainsTheDescription()
    {
        MysticLightException exception = new(-4, "Not initialized", "Failed to write.");

        Assert.AreEqual((-4, "Not initialized"), (exception.ErrorCode, exception.Description));
        Assert.AreEqual("Failed to write. (ErrorCode: -4, Not initialized)", exception.Message);
    }

    [TestMethod]
    public void TheProviderStartsStopped()
    {
        using MsiDeviceProvider provider = new();

        Assert.AreEqual("Msi", provider.Name);
        Assert.AreEqual(ProviderState.Stopped, provider.State);
        Assert.IsFalse(provider.SupportsControlHandoff);
    }

    [TestMethod]
    public async Task EveryDeviceIsLoadedWithSteadyLeds()
    {
        await using MsiFixture fixture = new();
        fixture.Sdk.AddDevice("MSI_VGA", 3);

        await fixture.Surface.AddProviderAsync(fixture.Provider);

        CollectionAssert.AreEquivalent(new[] { (RGBDeviceType.Mainboard, 6), (RGBDeviceType.GraphicsCard, 3) },
                                       fixture.Provider.Devices.Select(x => (x.DeviceInfo.DeviceType, x.Leds.Count)).ToArray());
        Assert.AreEqual(6, fixture.Sdk.CountStyle(MsiFixture.DEVICE_TYPE, "Steady"));
        Assert.AreEqual(3, fixture.Sdk.CountStyle("MSI_VGA", "Steady"));

        IRGBDevice graphicsCard = fixture.Provider.Devices.Single(x => x.DeviceInfo.DeviceType == RGBDeviceType.GraphicsCard);
        graphicsCard.Submit([.. Enumerable.Repeat(ProviderFixture.COLOR, graphicsCard.Leds.Count)]);
        fixture.Surface.Update();
        await fixture.WaitUntilAsync(() => fixture.HasShown("MSI_VGA", graphicsCard), "the colors are received");
    }

    [TestMethod]
    public async Task ARescanOnlySetsTheStyleOfNewDevices()
    {
        await using MsiFixture fixture = new();
        await fixture.Surface.AddProviderAsync(fixture.Provider);
        Assert.AreEqual(6, fixture.Sdk.GetStyleChanges(MsiFixture.DEVICE_TYPE));

        fixture.Sdk.AddDevice("MSI_VGA", 3);
        fixture.Provider.RequestRescan();
        await fixture.WaitUntilAsync(() => fixture.Provider.Devices.Length == 2, "the graphics card is loaded");

        Assert.AreEqual(6, fixture.Sdk.GetStyleChanges(MsiFixture.DEVICE_TYPE));
        Assert.AreEqual(3, fixture.Sdk.CountStyle("MSI_VGA", "Steady"));
    }

    [TestMethod]
    public async Task ADeviceThatIsBackGetsItsStyleAgain()
    {
        await using MsiFixture fixture = new();
        await fixture.Surface.AddProviderAsync(fixture.Provider);
        IRGBDevice device = fixture.Provider.Devices.Single();

        await fixture.UnplugAsync();
        await fixture.PlugAsync();
        await fixture.WaitUntilAsync(() => device.ConnectionState == DeviceConnectionState.Connected, "the device is connected again");
        Assert.AreEqual(6, fixture.Sdk.CountStyle(MsiFixture.DEVICE_TYPE, "Steady"));
    }

    [TestMethod]
    public async Task WithoutMsiCenterTheProviderIsUnavailable()
    {
        await using MsiFixture fixture = new();
        fixture.Sdk.IsRunning = false;

        ProviderStartResult result = await fixture.Provider.StartAsync();

        Assert.AreEqual(ProviderState.Unavailable, result.State);
        MysticLightException exception = Assert.IsInstanceOfType<MysticLightException>(result.Problems.Single().Exception);
        Assert.AreEqual((_MsiSDK.MLAPI_NO_IMPLEMENTED, "MSI Application not found or installed version not supported."), (exception.ErrorCode, exception.Description));
    }

    #endregion
}
