[RGB.NET](https://github.com/DarthAffe/RGB.NET) Device-Provider-Package for Corsair-Devices using the old CUE SDK.

## Usage
This provider follows the default pattern and does not require additional setup.

```csharp
await surface.AddProviderAsync(new CorsairLegacyDeviceProvider());
```

iCUE needs to be running. The provider connects to it when started and connects again if iCUE is restarted.  
The devices are read once per connection, so devices plugged in later are found after iCUE is restarted or the provider is started again.  
Devices connected to a controller, like fans, pumps or LED strips, are loaded as separate devices.

The CUE SDK only supports one connection per process, so only one `CorsairLegacyDeviceProvider` can be started at a time.

# Required SDK
This providers requires native SDK-dlls. (version < 4.x)   
You can get them directly from Corsair at [https://github.com/CorsairOfficial/cue-sdk/releases](https://github.com/CorsairOfficial/cue-sdk/releases)

Since the SDK-dlls are native it's important to use the correct architecture you're building your application for. (If in doubt you can always include both.)

### x64
`redist\x64\CUESDK.x64_2019.dll` from the SDK-zip needs to be distributed as `<application-directory>\x64\CUESDK.x64_2019.dll` (or simply named `CUESDK.dll`)

### x86
`redist\i386\CUESDK_2019.dll` from the SDK-zip needs to be distributed as `<application-directory>\x86\CUESDK_2019.dll` (or simply named `CUESDK.dll`)

You can use other, custom paths by adding them to `CorsairLegacyDeviceProviderOptions.LibrarySearchPaths`.
