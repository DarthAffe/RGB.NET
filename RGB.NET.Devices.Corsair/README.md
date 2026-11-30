[RGB.NET](https://github.com/DarthAffe/RGB.NET) Device-Provider-Package for Corsair-Devices.

## Usage
This provider follows the default pattern and does not require additional setup.

```csharp
await surface.AddProviderAsync(new CorsairDeviceProvider());
```

iCUE needs to be running. The provider connects to it when started and connects again if iCUE is restarted.  
Devices are found when iCUE reports them or USB-devices are plugged in or out, and every `DeviceWatchOptions.FallbackPollInterval` in case iCUE missed one.  
Devices connected to a controller, like fans, pumps or LED strips, are loaded as separate devices.

By default the control over the lighting is shared with iCUE. To take exclusive control, set `CorsairDeviceProviderOptions.ExclusiveAccess`:

```csharp
await surface.AddProviderAsync(new CorsairDeviceProvider(new CorsairDeviceProviderOptions { ExclusiveAccess = true }));
```

The iCUE SDK only supports one session per process, so only one `CorsairDeviceProvider` can be started at a time.

# Required SDK
This providers requires native SDK-dlls.   
You can get them directly from Corsair at [https://github.com/CorsairOfficial/cue-sdk/releases](https://github.com/CorsairOfficial/cue-sdk/releases)

(Developed and tested with iCUE SDK v4.0.84)

Since the SDK-dlls are native it's important to use the correct architecture you're building your application for. (If in doubt you can always include both.)

### x64
`redist\x64\iCUESDK.x64_2019.dll` from the SDK-zip needs to be distributed as `<application-directory>\x64\iCUESDK.x64_2019.dll` (or simply named `iCUESDK.dll`)

### x86 (only SDKs before v4.0.84) 
`redist\i386\iCUESDK_2019.dll` from the SDK-zip needs to be distributed as `<application-directory>\x86\iCUESDK_2019.dll` (or simply named `iCUESDK.dll`)

You can use other, custom paths by adding them to `CorsairDeviceProviderOptions.LibrarySearchPaths`.
