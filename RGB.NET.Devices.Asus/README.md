[RGB.NET](https://github.com/DarthAffe/RGB.NET) Device-Provider-Package for Asus-Devices.

## Usage
This provider follows the default pattern and does not require additional setup.

```csharp
await surface.AddProviderAsync(new AsusDeviceProvider());
```

The devices are read once when the provider starts and again if the Aura service is restarted, so devices plugged in later are found after a restart of the service or the provider.  
Only one `AsusDeviceProvider` can be started at a time.

Some notebooks have extra lights, like the ones under wide keys. They can be added to the keyboard through `AsusDeviceProviderOptions.KeyboardExtraLedMappings`.

# Required SDK
This provider requires the Aura SDK, which is installed with Armoury Crate (or the older Aura Sync).  
The interop types of `Interop.AuraServiceLib.dll` are embedded into the provider, so the dll doesn't have to be distributed with your application.
