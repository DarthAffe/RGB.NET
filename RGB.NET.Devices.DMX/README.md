[RGB.NET](https://github.com/DarthAffe/RGB.NET) Device-Provider-Package for E1.31 DMX-Devices.

## Usage
This provider does not load anything by default and requires the devices to be configured in the options.

```csharp
E131DMXDeviceDefinition spot = new("dmx-node.local") { Universe = 1, Model = "Spot" };
spot.AddLed(LedId.Custom1, 0, 1, 2); // red, green and blue on the first three channels

E131DMXDeviceDefinition bar = new("dmx-node.local") { Universe = 1, Model = "Bar" };
bar.AddLed(LedId.Custom1, 3, 4, 5);
bar.AddLed(LedId.Custom2, (6, c => c.R8), (7, c => c.G8), (8, c => c.B8), (9, _ => 255)); // with a dimmer channel at full

DMXDeviceProviderOptions options = new() { DeviceDefinitions = [spot, bar] };

await surface.AddProviderAsync(new DMXDeviceProvider(options));
```

Channels are counted from 0, channel 0 is the first DMX channel of the universe.  
You can also configure the port, the device type, manufacturer and model in the definition, and the CID and source name the receivers see in the options.

Devices of the same universe are sent together in one packet, so they can't share channels.  
The host names are resolved every `DeviceWatchOptions.PollInterval`. Devices whose receiver doesn't resolve are disconnected until it does again.  
The universes are sent at least once per second, every device at most 44 times per second like the fastest DMX does. `MinUpdateInterval` in the options changes the limit.  
If the control is released or the provider stops, the receivers are told that the universes aren't sent anymore.

# Required SDK
This provider does not require an additional SDK.
