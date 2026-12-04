[RGB.NET](https://github.com/DarthAffe/RGB.NET) Device-Provider-Package for LED strips controlled through [DDP](http://www.3waylabs.com/ddp/), like [WLED](https://kno.wled.ge/), [ESPixelStick](https://github.com/forkineye/ESPixelStick) or [FPP](https://github.com/FalconChristmas/fpp).

## Usage
This provider does not load anything by default and requires the devices to be configured in the options.

```csharp
DdpDeviceProviderOptions options = new()
{
    DeviceDefinitions =
    [
        new DdpDeviceDefinition("esps-desk.local", 60) { Model = "Desk" },
        new DdpDeviceDefinition("esps-desk.local", 30) { Offset = 60, Model = "Shelf" } // the LEDs after the first 60 on the same receiver
    ]
};

await surface.AddProviderAsync(new DdpDeviceProvider(options));
```

Every device is a strip of up to 2048 LEDs. `Offset` is the index of its first LED on the receiver, so several devices can share a receiver as long as their LEDs do not overlap.  
You can also configure the port, the device type, manufacturer and model in the definition.

DDP has no answers, so the provider cannot tell whether a receiver is on. The host names are resolved every `DeviceWatchOptions.PollInterval`, devices whose receiver does not resolve are disconnected until it does again.  
The colors are sent at least once per second, so receivers stay in their realtime mode. If the control is released or the provider stops, the receivers keep the last colors or show their own effects after their timeout.

For WLED-devices prefer the WLED provider, it reads the LEDs and the name from the device.

# Required SDK
This provider does not require an additional SDK.

The colors are sent as RGB with 8 bits per color to UDP port 4048 by default, split into packets of up to 480 LEDs.
