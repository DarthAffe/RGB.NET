using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.SteelSeries;
using RGB.NET.HID;

namespace RGB.NET.Devices.Tests.SteelSeries;

[TestClass]
public class SteelSeriesDeviceProviderTest
{
    #region Helper

    private static SteelSeriesDeviceDescriptor Descriptor(int productId)
    {
        Assert.IsTrue(SteelSeriesDeviceDefinitions.Default.TryGet(SteelSeriesDeviceDefinitions.VENDOR_ID, productId, out HidDeviceDefinition<SteelSeriesDeviceData> definition));
        return new SteelSeriesDeviceDescriptor("SteelSeries", definition);
    }

    private static SteelSeriesDeviceProviderOptions WithDevice(SteelSeriesDeviceData data)
        => new() { DeviceDefinitions = SteelSeriesDeviceDefinitions.Default.With([new(SteelSeriesDeviceDefinitions.VENDOR_ID, 0xFFFF, RGBDeviceType.Unknown, "Broken", data)]) };

    // No devices are created, nothing connected to the machine is touched
    private static SteelSeriesDeviceProviderOptions WithoutDevices(string corePropsPath)
        => new() { CorePropsPath = corePropsPath, DeviceTypes = RGBDeviceType.None, SessionRetry = { Enabled = false } };

    #endregion

    #region Tests

    [TestMethod]
    public void DevicesOfADeviceTypeShareTheirId()
    {
        // Aerox 3 and Rival 3
        Assert.AreEqual(Descriptor(0x1836).Id, Descriptor(0x184C).Id);
        // Rival 300 and Arctis 5
        Assert.AreEqual(Descriptor(0x1710).Id, Descriptor(0x12AA).Id);

        // Aerox 3 and Rival 300
        Assert.AreNotEqual(Descriptor(0x1836).Id, Descriptor(0x1710).Id);
        // Apex 7 and Apex 3
        Assert.AreNotEqual(Descriptor(0x1612).Id, Descriptor(0x161A).Id);
    }

    [TestMethod]
    public void AnotherDeviceOfTheSameDeviceTypeHasAnotherSignature()
    {
        // Rival 300 and Arctis 5, both two zones
        Assert.AreNotEqual(Descriptor(0x1710).LedSignature, Descriptor(0x12AA).LedSignature);
        // Apex 7 and Apex 7 TKL
        Assert.AreNotEqual(Descriptor(0x1612).LedSignature, Descriptor(0x1618).LedSignature);

        // Aerox 3 and Rival 3
        Assert.AreEqual(Descriptor(0x1836).LedSignature, Descriptor(0x184C).LedSignature);
    }

    [TestMethod]
    public void TheDeviceInfoTellsHowTheDeviceIsDriven()
    {
        SteelSeriesRGBDeviceInfo info = new(Descriptor(0x183C), "SteelSeries Rival 5");

        Assert.AreEqual(RGBDeviceType.Mouse, info.DeviceType);
        Assert.AreEqual("SteelSeries", info.Manufacturer);
        Assert.AreEqual("Rival 5", info.Model);
        Assert.AreEqual(new UsbId(0x1038, 0x183C), info.UsbId);
        Assert.AreEqual("SteelSeries Rival 5", info.DeviceName);
        Assert.AreEqual(SteelSeriesDeviceType.TenZone, info.SteelSeriesDeviceType);
    }

    [TestMethod]
    public void TheOptionsAreValid()
    {
        using SteelSeriesDeviceProvider provider = new();

        Assert.AreEqual("SteelSeries", provider.Name);
        Assert.AreEqual(ProviderState.Stopped, provider.State);
    }

    [TestMethod]
    public void TheDefaultsAreTheKnownDevices()
    {
        SteelSeriesDeviceProviderOptions options = new();

        Assert.AreSame(SteelSeriesDeviceDefinitions.Default, options.DeviceDefinitions);
        Assert.IsNull(options.CorePropsPath);
    }

    [TestMethod]
    public void DefinitionsAreRequired()
        => Assert.ThrowsExactly<ArgumentException>(() => new SteelSeriesDeviceProvider(new SteelSeriesDeviceProviderOptions { DeviceDefinitions = null! }));

    [TestMethod]
    public void TheTimeoutNeedsToBePositive()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new SteelSeriesDeviceProvider(new SteelSeriesDeviceProviderOptions { RequestTimeout = TimeSpan.Zero }));
        Assert.ThrowsExactly<ArgumentException>(() => new SteelSeriesDeviceProvider(new SteelSeriesDeviceProviderOptions { RequestTimeout = TimeSpan.FromSeconds(-1) }));
    }

    [TestMethod]
    public void DefinitionsNeedAKnownDeviceTypeAndZones()
    {
        LedMapping<SteelSeriesLedId> unknownZone = new LedMapping<SteelSeriesLedId> { { LedId.Mouse1, (SteelSeriesLedId)int.MaxValue } }.Freeze();

        Assert.ThrowsExactly<ArgumentException>(() => new SteelSeriesDeviceProvider(WithDevice(null!)));
        Assert.ThrowsExactly<ArgumentException>(() => new SteelSeriesDeviceProvider(WithDevice(new SteelSeriesDeviceData(null!, SteelSeriesDeviceType.OneZone))));
        Assert.ThrowsExactly<ArgumentException>(() => new SteelSeriesDeviceProvider(WithDevice(new SteelSeriesDeviceData(LedMappings.MouseOneZone, (SteelSeriesDeviceType)int.MaxValue))));
        Assert.ThrowsExactly<ArgumentException>(() => new SteelSeriesDeviceProvider(WithDevice(new SteelSeriesDeviceData(unknownZone, SteelSeriesDeviceType.OneZone))));
    }

    [TestMethod]
    public void ACustomDeviceCanBeAdded()
    {
        using SteelSeriesDeviceProvider provider = new(WithDevice(new SteelSeriesDeviceData(LedMappings.MouseThreeZone, SteelSeriesDeviceType.ThreeZone)));

        Assert.AreEqual("SteelSeries", provider.Name);
    }

    [TestMethod]
    public async Task TheSessionRegistersTheGameAndStopsIt()
    {
        await using TestGameSense gameSense = new();
        await using SteelSeriesDeviceProvider provider = new(WithoutDevices(gameSense.CorePropsPath));

        ProviderStartResult result = await provider.StartAsync();
        Assert.AreEqual(ProviderState.Ready, result.State);

        await provider.StopAsync();

        CollectionAssert.AreEqual(new[] { "/game_metadata", "/load_golisp_handlers", "/stop_game" }, gameSense.Requests.Select(x => x.Path).ToArray());
    }

    [TestMethod]
    public async Task WithoutSteelSeriesGGTheProviderIsUnavailable()
    {
        await using SteelSeriesDeviceProvider provider = new(WithoutDevices(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "coreProps.json")));

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Unavailable, result.State);
        Assert.AreEqual(ProviderProblemKind.ServiceUnavailable, result.Problems.Single().Kind);
    }

    [TestMethod]
    public async Task AnAddressOfAStoppedSteelSeriesGGMakesTheProviderUnavailable()
    {
        // SteelSeries GG leaves its coreProps.json behind when it is closed
        await using TestGameSense gameSense = new();
        await gameSense.StopAsync();
        await using SteelSeriesDeviceProvider provider = new(WithoutDevices(gameSense.CorePropsPath));

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Unavailable, result.State);
        Assert.AreEqual(ProviderProblemKind.ServiceUnavailable, result.Problems.Single().Kind);
    }

    [TestMethod]
    public async Task ARefusedRegistrationMakesTheProviderUnavailable()
    {
        await using TestGameSense gameSense = new();
        gameSense.StatusCode = HttpStatusCode.InternalServerError;
        await using SteelSeriesDeviceProvider provider = new(WithoutDevices(gameSense.CorePropsPath));

        ProviderStartResult result = await provider.StartAsync();

        Assert.AreEqual(ProviderState.Unavailable, result.State);
        // The registration failed, there is no game to stop
        Assert.HasCount(1, gameSense.Requests);
    }

    #endregion
}
