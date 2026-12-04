[RGB.NET](https://github.com/DarthAffe/RGB.NET) Device-Provider-Package for Dynamic Lighting (HID LampArray) devices of Windows.

## Usage
This provider follows the default pattern and controls the devices through the [RGB.NET Dynamic Lighting Proxy](https://github.com/DarthAffe/RGB.NET-DynamicLightingProxy).

```csharp
await surface.AddProviderAsync(new DynamicLightingDeviceProvider());
```

Windows only lets packaged apps control Dynamic Lighting devices in the background, and only the one chosen in the settings. The proxy is such an app, the provider talks to it over a local named pipe. It only talks to the proxy of its own user, a pipe of that name that belongs to another user is refused and the provider tries again later.

1. Install the proxy and start it once, it starts with Windows from then on.
2. Choose it in Settings > Personalization > Dynamic Lighting > Background light control.

The provider connects again if the proxy is restarted and picks up devices that are plugged in or unplugged right away.

## What the devices show
The provider claims every device it loads, so no other app of the proxy can use them at the same time. Devices another app claimed are loaded once it lets go of them.  
A claim can take a while: the proxy answers once Windows handed the device over, which took more than 10 seconds on some devices. The provider doesn't wait for it, the device is loaded right away and gets the colors it was set to once the claim is answered. `ClaimTimeout` sets how long the proxy may take; a claim that fails disconnects the device until the proxy offers it again.  
Windows only shows the colors while the proxy is chosen under Background light control, the device is switched on there, and no app in the foreground with its own Dynamic Lighting support took it. The provider keeps the devices meanwhile and logs it. A device that isn't shown for a while gets a warning in the log that points to the settings.  
`ReleaseControlAsync` gives the devices back, Windows shows its own effect on them until `ResumeControlAsync`.

## LEDs
Every lamp is an LED of 10 x 10 mm at the position the device reports. Lamps under a key of a keyboard get the LED of the key, by its position (like a US keyboard would label it, whatever the layout). All other lamps are numbered in the range of the device type, like `Keyboard_Custom1` or `Chassis1`.

## Devices of other providers
Many devices with Dynamic Lighting support are controlled by their vendor's provider as well, they show up twice then. Leave them out of one of the providers with `DeviceFilter`, for example:

```csharp
await surface.AddProviderAsync(new DynamicLightingDeviceProvider(new DynamicLightingDeviceProviderOptions
{
    DeviceFilter = descriptor => descriptor is DynamicLightingDeviceDescriptor { VendorId: not 0x1532 }
}));
```

# Required SDK
This provider does not require an additional SDK, but the RGB.NET Dynamic Lighting Proxy needs to be running.
