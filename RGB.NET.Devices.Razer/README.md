[RGB.NET](https://github.com/DarthAffe/RGB.NET) Device-Provider-Package for Razer-Devices.

## Usage
This provider follows the default pattern and does not require additional setup.

```csharp
await surface.AddProviderAsync(new RazerDeviceProvider());
```

Since the Razer SDK does not provide device information, devices are found by their HID-definitions.  
Devices that aren't defined are detected by their LampArray (Windows Dynamic Lighting) or, if they don't have one, by the range of their product id. This can be changed with `RazerDeviceProviderOptions.Detection`.  
Every detected device is logged with its ids. If a device is detected wrong, you can fix it by adding a definition for it.  
The definitions are JSON files, the known devices are embedded into the provider. Additional ones are loaded from a file of your own:

```json
{
  "format": 1,
  "vendorId": "0x1532",
  "devices": [
    { "productId": "0x1234", "type": "Mouse", "model": "New Mouse", "ledMapping": "Mouse", "endpoint": "Mouse" },
    { "productId": "0x1235", "type": "Mouse", "model": "Other Mouse", "ledMapping": { "Mouse1": 0, "Mouse2": 7 }, "endpoint": "Mouse" }
  ]
}
```

```csharp
RazerDeviceProviderOptions options = new() { DeviceDefinitions = RazerDeviceDefinitions.Default.With(RazerDeviceDefinitions.Load("my-devices.json")) };

await surface.AddProviderAsync(new RazerDeviceProvider(options));
```

`ledMapping` is the name of one of the `LedMappings` (`Keyboard`, `Blade`, `BlackWidowV4LowProfileHyperSpeed`, `Mouse`, `Mousepad`, `Headset`, `Keypad` or `ChromaLink`)
or maps the LED ids to the index of the LED in the grid of the endpoint (row * columns + column). The mappings of mousepads, headsets, keypads and ChromaLink devices are empty, so they use every LED of their endpoint. `endpoint` is a single `RazerEndpointType`.  
Invalid files throw a `HidDefinitionException` with the line and position of the problem. Definitions can also be added in code:

```csharp
RazerDeviceDefinitions.Default.With([new(RazerDeviceDefinitions.VENDOR_ID, 0x1234, RGBDeviceType.Mouse, "New Mouse", new RazerDeviceData(LedMappings.Mouse, RazerEndpointType.Mouse))]);
```

The SDK can't control multiple devices using the same endpoint separately, so only the first device found for each endpoint is loaded.

To drive the Chroma emulator without the devices being connected, set `RazerDeviceProviderOptions.LoadEmulatorDevices` to the endpoints to load.

# Required SDK
The SDK needs to be installed inside Synapse by the user and is not redistributed.
