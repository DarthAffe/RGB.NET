[RGB.NET](https://github.com/DarthAffe/RGB.NET) Hosting-Package.

Adds RGB.NET to the `IServiceCollection` of a [.NET Generic Host](https://learn.microsoft.com/dotnet/core/extensions/generic-host), for example in a worker service or an app using dependency injection.

## Usage
```csharp
HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);

builder.Services.AddRgbNet(rgb => rgb
    .AddProvider<CorsairDeviceProvider, CorsairDeviceProviderOptions>()
    .AddProvider<WledDeviceProvider, WledDeviceProviderOptions>(options => options.DeviceDefinitions.Add(new WledDeviceDefinition("192.168.1.42")))
    .UpdatesPerSecond(60));

using IHost host = builder.Build();
await host.RunAsync();
```

The `RGBSurface` and every provider are singletons in the container, so they can be injected anywhere:
```csharp
public sealed class RainbowService(RGBSurface surface) : BackgroundService { ... }
```

A provider is created with `ActivatorUtilities`: its options are passed to the constructor, everything else (like the `ILoggerFactory`) is taken from the container. A provider type can be added more than once, each call adds its own instance with its own name (like `OpenRGBDeviceProviderOptions.Name`), since the surface doesn't take two providers with the same name. They can be resolved as `IEnumerable<IRGBDeviceProvider>`, the provider type itself resolves to the last one added.

## Start and Stop
When the host starts, all providers are created first, so invalid options fail the start before a device is touched. Invalid definitions, like a WLED-device with a bad address, don't fail it, they are skipped and logged. Then they are started and attached to the surface concurrently. Each start waits at most for the `StartTimeout` of its provider, a provider that isn't ready by then stays attached and keeps trying in the background. After that the timer of the surface is started.

When the host stops, the timer is stopped first, then the providers are detached and stopped one after another in reverse order.

## Configuration
Options can be bound to a section of the configuration. The action runs after binding, so it can set values the configuration can't, like filters:
```csharp
builder.Services.AddRgbNet(rgb => rgb
    .AddProvider<CorsairDeviceProvider, CorsairDeviceProviderOptions>(builder.Configuration.GetSection("RgbNet:Corsair"),
                                                                       options => options.DeviceFilter = device => device.Model != "Void"));
```
```json
{
  "RgbNet": {
    "Corsair": {
      "DeviceTypes": "Keyboard, Mouse",
      "StartTimeout": "00:00:05"
    }
  }
}
```
Binding uses reflection, so these overloads are marked as not trim- and AOT-safe. Trimmed or AOT-compiled apps set the options in the action instead.

## Surface and Devices
```csharp
builder.Services.AddRgbNet(rgb => rgb
    .AddProvider<CorsairDeviceProvider, CorsairDeviceProviderOptions>()
    // read once when the surface is created
    .ConfigureSurface(options => options.ClearAfterCommit = false)
    // applies to every provider, here layouts from the RGB.NET.Layout-package
    .ConfigureAttach(options => options.UseLayouts(new FileSystemLayoutResolver("Layouts")))
    // runs before a device is attached, here to restore a saved position with a service of the app
    .OnDeviceAdding((services, device) => services.GetRequiredService<DevicePositions>().Restore(device)));
```

The timer runs with 30 frames per second by default. `UseManualUpdates()` doesn't start it, if the app updates the surface itself or adds its own `IUpdateTrigger`.

The [samples](https://github.com/DarthAffe/RGB.NET/tree/master/Samples) contain a worker service and a WPF app using this package.
