[RGB.NET](https://github.com/DarthAffe/RGB.NET) Device-Provider-Package for Wooting-Devices.

## Usage
This package contains two providers. Use one of them, both control the same devices.

### Native SDK
The `WootingDeviceProvider` uses the native Wooting RGB SDK.

```csharp
await surface.AddProviderAsync(new WootingDeviceProvider());
```

Keyboards and the UwU RGB are supported. The SDK has no device events, so the devices are enumerated when USB-devices are plugged in or out and every `DeviceWatchOptions.FallbackPollInterval`.  
The SDK only looks for devices while none is connected. A device plugged in next to a connected one is found after the provider restarts, after the control is released and resumed, or after a write failed, which happens when a device is unplugged while it's written.  
The SDK only supports one user per process, so only one `WootingDeviceProvider` can be started at a time.

### gRPC-service
The `WootingGrpcDeviceProvider` uses the Wooting RGB gRPC-service and needs no native SDK.

```csharp
await surface.AddProviderAsync(new WootingGrpcDeviceProvider());
```

The service is expected at `http://127.0.0.1:50051`. Use `WootingGrpcDeviceProviderOptions.Address` for another address.

# Required SDK
The `WootingDeviceProvider` requires native SDK-dlls.   
You can get them directly from Wooting at [https://github.com/WootingKb/wooting-rgb-sdk/releases](https://github.com/WootingKb/wooting-rgb-sdk/releases)

Since the SDK-dlls are native it's important to use the correct architecture you're building your application for. (If in doubt you can always include both.)

### Windows x64
`wooting-rgb-sdk64.dll` from the x64-zip needs to be distributed as `<application-directory>\x64\wooting-rgb-sdk64.dll`

### Windows x86
`wooting-rgb-sdk.dll` from the x86-zip needs to be distributed as `<application-directory>\x86\wooting-rgb-sdk.dll`

### Linux
`libwooting-rgb-sdk.so` needs to be distributed as `<application-directory>/x64/libwooting-rgb-sdk.so`

### macOS
`libwooting-rgb-sdk.dylib` needs to be distributed as `<application-directory>/x64/libwooting-rgb-sdk.dylib`

You can use other, custom paths by adding them to `WootingDeviceProviderOptions.LibrarySearchPaths`.
