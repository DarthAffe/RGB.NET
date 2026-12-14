[RGB.NET](https://github.com/DarthAffe/RGB.NET) Device-Provider-Package for msi-Devices.

## Usage
This provider follows the default pattern and does not require additional setup.

```csharp
await surface.AddProviderAsync(new MsiDeviceProvider());
```

Mainboards, graphics cards and mice are supported. A LED of a mainboard is one of its LED headers, a LED of the graphics card device is one graphics card.  
The devices are read once when the provider starts, so devices plugged in later are found after the provider is started again.  
The Mystic Light SDK only supports one connection per process, so only one `MsiDeviceProvider` can be started at a time.

# Required SDK
This providers requires native SDK-dlls.   
You can get them directly from Msi at [https://de.msi.com/Landing/mystic-light-rgb-gaming-pc/download](https://de.msi.com/Landing/mystic-light-rgb-gaming-pc/download) (Direct Link: [https://download.msi.com/uti_exe/Mystic_light_SDK.zip](https://download.msi.com/uti_exe/Mystic_light_SDK.zip))

Since the SDK-dlls are native it's important to use the correct architecture you're building your application for. (If in doubt you can always include both.)

### x64
`MysticLight_SDK_x64.dll` from the SDK-zip needs to be distributed as `<application-directory>\x64\MysticLight_SDK.dll`

### x86
`MysticLight_SDK.dll` from the SDK-zip needs to be distributed as `<application-directory>\x86\MysticLight_SDK.dll`

You can use other, custom paths by adding them to `MsiDeviceProviderOptions.LibrarySearchPaths`.
