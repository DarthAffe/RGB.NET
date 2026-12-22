[RGB.NET](https://github.com/DarthAffe/RGB.NET) Device-Provider-Package for OpenRGB-Devices.

## Usage
This provider follows the default pattern and connects to the OpenRGB SDK server on `127.0.0.1:6742`.

```csharp
await surface.AddProviderAsync(new OpenRGBDeviceProvider());
```

The SDK server needs to be enabled in OpenRGB. The provider connects again if OpenRGB is restarted and picks up changes of its device list right away.  
Other servers are set in the options, one provider connects to all of them:

```csharp
await surface.AddProviderAsync(new OpenRGBDeviceProvider(new OpenRGBDeviceProviderOptions
{
    Servers = [new OpenRGBServerDefinition("127.0.0.1"), new OpenRGBServerDefinition("192.168.0.42", key: "livingroom")]
}));
```

The key of a server is part of the ids of its devices and is `host:port` by default. Set one to keep the ids if the server moves to another address.  
Every server is connected on its own: a server that is lost only disconnects its own devices and is connected again as set by `SessionRetry`. The provider is only unavailable while no server is connected.

The colors are sent again every `HeartbeatInterval` (1 second by default), and the `Direct` mode is set again when the device list changes, a device returns or `ResumeControlAsync` is called. That brings devices back that lost their colors, for example after a wake.

Only devices with a `Direct` mode are loaded and switched to it. Set `OpenRGBDeviceProviderOptions.IncludeDevicesWithoutDirectMode` to load the others as well.  
LED strips, mainboards and speakers are loaded as a device per zone, see `OpenRGBDeviceProviderOptions.PerZoneDeviceTypes`. Zones split into segments in OpenRGB are loaded as a device per segment.  
OpenRGB only takes the colors of a whole controller. Zones without a device, for example because of a `DeviceFilter`, are sent with the colors OpenRGB reported when the device list was last read.

# Required SDK
This provider does not require an additional SDK, but OpenRGB needs to be running with its SDK server enabled.
