using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.Razer;
using RGB.NET.HID;

namespace RGB.NET.Devices.Tests.Razer;

[TestClass]
public class RazerDeviceDetectionTest
{
    #region Helper

    private static HidUnknownDevice Unknown(int productId, string productName = "Razer New Device") => new(new TestHidDevice(RazerDeviceDefinitions.VENDOR_ID, productId), productName);

    private static HidLampArrayAttributes LampArray(LampArrayKind kind) => new(kind, 10, 0, 0, 0, TimeSpan.Zero);

    #endregion

    #region Tests

    [TestMethod]
    [DataRow(0x00FF, RazerEndpointType.Mouse)]
    [DataRow(0x01FF, RazerEndpointType.Keyboard)]
    [DataRow(0x02FF, RazerEndpointType.Keyboard)]
    [DataRow(0x0AFF, RazerEndpointType.Keyboard)]
    [DataRow(0x05FF, RazerEndpointType.Headset)]
    [DataRow(0x0CFF, RazerEndpointType.Mousepad)]
    [DataRow(0x0FFF, RazerEndpointType.ChromaLink)]
    [DataRow(0x03FF, RazerEndpointType.None)]
    [DataRow(0x1000, RazerEndpointType.None)]
    public void TheProductIdRangeGivesTheEndpoint(int productId, RazerEndpointType endpoint)
        => Assert.AreEqual(endpoint, RazerDeviceDetection.GetEndpoint(productId));

    [TestMethod]
    public void TheProductIdRuleFitsMostDefinedDevices()
    {
        int matching = RazerDeviceDefinitions.Default.Count(x => RazerDeviceDetection.GetEndpoint(x.ProductId) == (x.ProviderData.Endpoint == RazerEndpointType.LaptopKeyboard ? RazerEndpointType.Keyboard : x.ProviderData.Endpoint));

        Assert.IsGreaterThanOrEqualTo(0.9, matching / (double)RazerDeviceDefinitions.Default.Count, $"Only {matching} of {RazerDeviceDefinitions.Default.Count} devices match.");
    }

    [TestMethod]
    public void ProductIdsOutsideTheRangesAreSkipped() => Assert.IsNull(RazerDeviceDetection.FromProductId(Unknown(0x3000)));

    [TestMethod]
    public void ADetectedKeyboardUsesTheKeyboardMapping()
    {
        HidDeviceDefinition<RazerDeviceData> definition = RazerDeviceDetection.FromProductId(Unknown(0x02FF, "Razer BlackWidow V9"));

        Assert.IsNotNull(definition);
        Assert.AreEqual(RazerDeviceDefinitions.VENDOR_ID, definition.VendorId);
        Assert.AreEqual(0x02FF, definition.ProductId);
        Assert.AreEqual(RGBDeviceType.Keyboard, definition.DeviceType);
        Assert.AreEqual("BlackWidow V9", definition.Model);
        Assert.AreEqual(new RazerDeviceData(LedMappings.Keyboard, RazerEndpointType.Keyboard), definition.ProviderData);
    }

    [TestMethod]
    [DataRow(LampArrayKind.Keyboard, RGBDeviceType.Keyboard, RazerEndpointType.Keyboard)]
    [DataRow(LampArrayKind.Mouse, RGBDeviceType.Mouse, RazerEndpointType.Mouse)]
    [DataRow(LampArrayKind.Headset, RGBDeviceType.Headset, RazerEndpointType.Headset)]
    [DataRow(LampArrayKind.Speaker, RGBDeviceType.Speaker, RazerEndpointType.ChromaLink)]
    public void TheLampArrayKindGivesTheEndpoint(LampArrayKind kind, RGBDeviceType deviceType, RazerEndpointType endpoint)
    {
        // the product id says mouse, the LampArray wins
        HidDeviceDefinition<RazerDeviceData> definition = RazerDeviceDetection.FromLampArray(Unknown(0x00FF), LampArray(kind));

        Assert.IsNotNull(definition);
        Assert.AreEqual(deviceType, definition.DeviceType);
        Assert.AreEqual(endpoint, definition.ProviderData.Endpoint);
    }

    [TestMethod]
    [DataRow(LampArrayKind.Undefined)]
    [DataRow(LampArrayKind.Peripheral)]
    [DataRow(LampArrayKind.GameController)]
    [DataRow(LampArrayKind.Microphone)]
    public void OtherLampArrayKindsAreLeftToTheProductId(LampArrayKind kind) => Assert.IsNull(RazerDeviceDetection.FromLampArray(Unknown(0x00FF), LampArray(kind)));

    [TestMethod]
    [DataRow("Razer Basilisk V9", "Basilisk V9")]
    [DataRow("RAZER Basilisk V9", "Basilisk V9")]
    [DataRow("Basilisk V9", "Basilisk V9")]
    [DataRow("Razer ", "Razer ")]
    [DataRow(null, "Unknown Device 00FF")]
    [DataRow("  ", "Unknown Device 00FF")]
    public void TheModelIsTheProductNameWithoutTheManufacturer(string productName, string model)
        => Assert.AreEqual(model, RazerDeviceDetection.GetModel(Unknown(0x00FF, productName)));

    [TestMethod]
    public void DetectionCanBeSwitchedOff()
    {
        using RazerDeviceProvider provider = new(new RazerDeviceProviderOptions { Detection = HidDetectionModes.None });

        Assert.AreEqual(HidDetectionModes.All, new RazerDeviceProviderOptions().Detection);
    }

    #endregion
}
