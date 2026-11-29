[RGB.NET](https://github.com/DarthAffe/RGB.NET) Device-Provider-Package for Razer-Devices.

## Usage
This provider follows the default pattern and does not require additional setup.

```csharp
await surface.AddProviderAsync(new RazerDeviceProvider());
```

Since the Razer SDK does not provide device information only known devices will work.  
You can add detection for additional devices by adding definitions for them:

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
