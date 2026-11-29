[RGB.NET](https://github.com/DarthAffe/RGB.NET) Device-Provider-Package for Razer-Devices.

## Usage
This provider follows the default pattern and does not require additional setup.

```csharp
await surface.AddProviderAsync(new RazerDeviceProvider());
```

Since the Razer SDK does not provide device information, devices are found by their HID-definitions.  
Devices that aren't defined are detected by their LampArray (Windows Dynamic Lighting) or, if they don't have one, by the range of their product id. This can be changed with `RazerDeviceProviderOptions.Detection`.  
Every detected device is logged with its ids. If a device is detected wrong, you can fix it by adding a definition for it:

```csharp
RazerDeviceProviderOptions options = new()
{
    DeviceDefinitions = RazerDeviceDefinitions.Default.With(
    [
        new(RazerDeviceDefinitions.VENDOR_ID, 0x1234, RGBDeviceType.Mouse, "New Mouse", new RazerDeviceData(LedMappings.Mouse, RazerEndpointType.Mouse))
    ])
};

await surface.AddProviderAsync(new RazerDeviceProvider(options));
```

The SDK can't control multiple devices using the same endpoint separately, so only the first device found for each endpoint is loaded.

To drive the Chroma emulator without the devices being connected, set `RazerDeviceProviderOptions.LoadEmulatorDevices` to the endpoints to load.

# Required SDK
The SDK needs to be installed inside Synapse by the user and is not redistributed.
