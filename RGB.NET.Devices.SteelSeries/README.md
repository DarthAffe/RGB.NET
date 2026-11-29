[RGB.NET](https://github.com/DarthAffe/RGB.NET) Device-Provider-Package for Steel Series-Devices.

## Usage
This provider follows the default pattern and does not require additional setup.

```csharp
await surface.AddProviderAsync(new SteelSeriesDeviceProvider());
```

Since the Steel Series SDK does not provide device information, devices are found by their HID-definitions.  
You can add detection for additional devices by adding definitions for them:

```csharp
SteelSeriesDeviceProviderOptions options = new()
{
    DeviceDefinitions = SteelSeriesDeviceDefinitions.Default.With(
    [
        new(SteelSeriesDeviceDefinitions.VENDOR_ID, 0x1234, RGBDeviceType.Mouse, "New Mouse", new(LedMappings.MouseThreeZone, SteelSeriesDeviceType.ThreeZone))
    ])
};

await surface.AddProviderAsync(new SteelSeriesDeviceProvider(options));
```

The SDK can't control multiple devices of the same `SteelSeriesDeviceType` separately, so only the first device of each type is loaded.

# Required SDK
This provider does not require an additional SDK, but SteelSeries GG (SteelSeries Engine) needs to be running on Windows or macOS.  
The devices are driven through its GameSense API, the address is read from the `coreProps.json` it writes. You can use another location by setting `SteelSeriesDeviceProviderOptions.CorePropsPath`.
