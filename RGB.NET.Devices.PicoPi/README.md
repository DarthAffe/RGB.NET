[RGB.NET](https://github.com/DarthAffe/RGB.NET) Device-Provider-Package for RGB.NET-Devices based on the Raspberry Pi Pico.

To create your own Raspberry PI Pico based controller check the RGB.NET Firmware at [https://github.com/DarthAffe/RGB.NET-PicoPi](https://github.com/DarthAffe/RGB.NET-PicoPi)

This provider needs firmware v2. A Pico running firmware v1 is logged once and skipped, flash firmware v2 from the [releases](https://github.com/DarthAffe/RGB.NET-PicoPi/releases).

## Usage
This provider follows the default pattern and does not require additional setup.

```csharp
await surface.AddProviderAsync(new PicoPiDeviceProvider());
```

Every channel with LEDs is loaded as its own device, with up to 2048 LEDs. All channels of a Pico change at the same time.

By default the provider sends the colors through the bulk-interface if it can be opened, through HID otherwise. You can choose the interface yourself:

```csharp
await surface.AddProviderAsync(new PicoPiDeviceProvider(new PicoPiDeviceProviderOptions { UpdateMode = UpdateMode.Bulk }));
```

If your firmware is built with other ids, add a definition for them:

```csharp
PicoPiDeviceProviderOptions options = new()
{
    DeviceDefinitions = PicoPiDeviceDefinitions.Default.With(
    [
        new(0x1234, 0x5678, RGBDeviceType.LedStripe, "My Controller", null)
    ])
};

await surface.AddProviderAsync(new PicoPiDeviceProvider(options));
```

The LED counts and pins of the channels are configured on the [configuration page](https://darthaffe.github.io/RGB.NET-PicoPi/) in a browser with WebHID (Chrome or Edge). The Pico stores them and restarts, the provider finds it again with the new channels.

# Required SDK
This provider does not require an additional SDK.  
The bulk-interface is accessed through libusb, the application has to come with libusb-1.0. Without it the colors are sent through HID.  
On Windows firmware v2 has WinUSB bound to its bulk-interface, no driver has to be installed. On Linux the device needs the same permissions as for HID, see the readme of the firmware.
