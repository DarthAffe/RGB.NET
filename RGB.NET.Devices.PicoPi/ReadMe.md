[RGB.NET](https://github.com/DarthAffe/RGB.NET) Device-Provider-Package for RGB.NET-Devices based on the Raspi Pi Pico.

To create your own Raspberry PI Pico based controller check the RGB.NET Firmware at [https://github.com/DarthAffe/RGB.NET-PicoPi](https://github.com/DarthAffe/RGB.NET-PicoPi)

## Usage
This provider follows the default pattern and does not require additional setup.

```csharp
await surface.AddProviderAsync(new PicoPiDeviceProvider());
```

Every channel with LEDs is loaded as its own device.

By default the provider uses bulk-updates if the firmware supports them and more than 40 LEDs are connected, HID-updates otherwise. You can choose the endpoint yourself:

```csharp
await surface.AddProviderAsync(new PicoPiDeviceProvider(new PicoPiDeviceProviderOptions { UpdateMode = UpdateMode.BULK }));
```

If your firmware is built with other ids, add a definition for them:

```csharp
PicoPiDeviceProviderOptions options = new()
{
    DeviceDefinitions = PicoPiDeviceDefinitions.Default.With(
    [
        new(0x1234, 0x5678, RGBDeviceType.LedStripe, "My Controller", new(LedMappings.StripeMapping))
    ])
};

await surface.AddProviderAsync(new PicoPiDeviceProvider(options));
```

The LED counts and pins of the channels are configured with `PicoPiSDK.SetLedCounts` and `PicoPiSDK.SetPins`. The values are stored on the device.

# Required SDK
This provider does not require an additional SDK.  
Bulk-updates require the libusb driver to be installed for the bulk-interface of the device.
