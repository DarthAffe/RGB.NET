[RGB.NET](https://github.com/DarthAffe/RGB.NET) Device-Provider-Package for OpenRGB-Devices.

## Usage
This provider follows the default pattern and connects to the OpenRGB SDK server on `127.0.0.1:6742`.

```csharp
await surface.AddProviderAsync(new OpenRGBDeviceProvider());
```

The SDK server needs to be enabled in OpenRGB. The provider connects again if OpenRGB is restarted and picks up changes of its device list right away.  
Other servers are set in the options. A provider connects to one server, use a provider per server and give each its own name, so the ids of their devices can't collide:

```csharp
await surface.AddProviderAsync(new OpenRGBDeviceProvider(new OpenRGBDeviceProviderOptions { Name = "OpenRGB-Livingroom", Host = "192.168.0.42" }));
```

Only devices with a `Direct` mode are loaded and switched to it. Set `OpenRGBDeviceProviderOptions.IncludeDevicesWithoutDirectMode` to load the others as well.  
LED strips, mainboards and speakers are loaded as a device per zone, see `OpenRGBDeviceProviderOptions.PerZoneDeviceTypes`. Zones split into segments in OpenRGB are loaded as a device per segment.

# Required SDK
This provider does not require an additional SDK, but OpenRGB needs to be running with its SDK server enabled.
