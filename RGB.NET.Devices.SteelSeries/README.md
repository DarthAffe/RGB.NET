[RGB.NET](https://github.com/DarthAffe/RGB.NET) Device-Provider-Package for Steel Series-Devices.

## Usage
This provider follows the default pattern and does not require additional setup.

```csharp
await surface.AddProviderAsync(new SteelSeriesDeviceProvider());
```

Since the Steel Series SDK does not provide device information, devices are found by their HID-definitions.  
You can add detection for additional devices by adding definitions for them.  
The definitions are JSON files, the known devices are embedded into the provider. Additional ones are loaded from a file of your own:

```json
{
  "format": 1,
  "vendorId": "0x1038",
  "devices": [
    { "productId": "0x1234", "type": "Mouse", "model": "New Mouse", "ledMapping": "MouseThreeZone", "deviceType": "ThreeZone" },
    { "productId": "0x1235", "type": "Mouse", "model": "Other Mouse", "ledMapping": { "Mouse1": "ZoneOne", "Mouse2": "ZoneTwo" }, "deviceType": "TwoZone" }
  ]
}
```

```csharp
SteelSeriesDeviceProviderOptions options = new() { DeviceDefinitions = SteelSeriesDeviceDefinitions.Default.With(SteelSeriesDeviceDefinitions.Load("my-devices.json")) };

await surface.AddProviderAsync(new SteelSeriesDeviceProvider(options));
```

`ledMapping` is the name of one of the `LedMappings` or maps the LED ids to `SteelSeriesLedId`s, `deviceType` is the `SteelSeriesDeviceType` the GameSense API addresses the device with.  
Invalid files throw a `HidDefinitionException` with the line and position of the problem. Definitions can also be added in code:

```csharp
SteelSeriesDeviceDefinitions.Default.With([new(SteelSeriesDeviceDefinitions.VENDOR_ID, 0x1234, RGBDeviceType.Mouse, "New Mouse", new(LedMappings.MouseThreeZone, SteelSeriesDeviceType.ThreeZone))]);
```

The SDK can't control multiple devices of the same `SteelSeriesDeviceType` separately, so only the first device of each type is loaded.

# Required SDK
This provider does not require an additional SDK, but SteelSeries GG (SteelSeries Engine) needs to be running on Windows or macOS.  
The devices are driven through its GameSense API, the address is read from the `coreProps.json` it writes. You can use another location by setting `SteelSeriesDeviceProviderOptions.CorePropsPath`.
