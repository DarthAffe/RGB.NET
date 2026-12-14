[RGB.NET](https://github.com/DarthAffe/RGB.NET) Device-Provider-Package for [LIFX](https://www.lifx.com/)-devices.

## Usage
This provider does not load anything by default. The devices are configured in the options, or found by a search in the network.

```csharp
LifxDeviceProviderOptions options = new()
{
    DeviceDefinitions = [new LifxDeviceDefinition("lifx-desk.local"), new LifxDeviceDefinition("192.168.0.42")]
};

await surface.AddProviderAsync(new LifxDeviceProvider(options));
```

You can also override the manufacturer and device model in the definition.

To drive every LIFX-device that answers in the local network, enable the search:

```csharp
LifxDeviceProviderOptions options = new() { Discovery = { Enabled = true } };
```

The search is sent to the broadcast address of the local network. `Discovery.Address` can be set to the broadcast address of another network. Configured devices keep their configuration if they are found by the search as well.

The devices are checked every `DeviceWatchOptions.PollInterval`, devices that are switched off are disconnected and connected again once they answer.  
Devices are identified by their serial number, so a device configured twice, for example by name and by IP, is only loaded once.

Every zone of a device is a LED:
- Bulbs have one LED.
- Strips like the Lightstrip, Beam, Neon or String have a LED per zone, starting at the controller. Up to 2048 zones are supported.
- Devices with a matrix like the Tile, Candle, Ceiling or Luna have a LED per zone. The tiles of a chain are placed as set in the LIFX app.

There is no list of products in the provider. A device new to the provider is asked which zones it has, a device without zones needs the whole `RequestTimeout` (1 second by default) for that once.

Lights that are off are switched on and firmware effects are stopped when the provider takes control. The devices keep the last colors when the provider stops or releases the control.

# Required SDK
This provider does not require an additional SDK.

The devices are controlled through the [LIFX LAN protocol](https://lan.developer.lifx.com/) on UDP port 56700. LIFX-devices are only reachable over IPv4.  
The colors are sent at most every 50 ms, since a device handles only a limited number of messages per second.
