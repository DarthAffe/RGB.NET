[RGB.NET](https://github.com/DarthAffe/RGB.NET) Core-Package.

Required to use RGB.NET

## Getting Started
```csharp
// Create a surface - this is where all devices belong to
await using RGBSurface surface = new();

// Add the providers of your devices - check out the RGB.NET.Devices-packages for more information
// The provider is started and its devices are attached, devices plugged in later are attached as well
// The surface owns the provider and disposes it together with itself
ProviderStartResult result = await surface.AddProviderAsync(new MyDeviceProvider());

// Automatically align devices to not overlap - you can ofc also move them by hand
surface.AlignDevices();

// Update the surface 60 times per second
surface.StartUpdating(updatesPerSecond: 60);
```

`ProviderStartResult` contains the state of the provider, the devices it found and the problems it ran into, like a missing SDK or a service that isn't running.
A provider that can't connect yet keeps retrying as set by `RGBDeviceProviderOptions.SessionRetry`.

Invalid options throw when the provider is created. An invalid definition of a device or connection, like a DMX-device with a bad host name, only skips that definition. It's logged and every start reports it as `ProviderProblemKind.InvalidConfiguration`, the valid ones are loaded. `RGBDeviceProviderOptions.GetProblems()` checks options up front, for example to show the problems in a settings dialog.

The surface stops and disposes the providers it owns, which are all by default (`ProviderAttachOptions.OwnsProvider`). Set it to `false` for a provider that is used longer than the surface or disposed by someone else. Which devices are attached can be filtered with `ProviderAttachOptions.Filter`.

Stopping a provider or releasing its control doesn't write colors that are still pending, like a frame a rate limited device didn't get yet. To send the last frame first, wait for it:
```csharp
surface.Update();
await provider.WaitForPendingWritesAsync();
await surface.RemoveProviderAsync(provider);
```

Instead of the timer the surface can be updated manually with `surface.Update()`, or by any `IUpdateTrigger` added with `surface.AddUpdateTrigger`.

## Devices
Devices come and go while a provider runs. Unplugged devices are kept with their LEDs and settings and are used again once the same hardware returns.
```csharp
surface.DevicesChanged += (_, e) =>
{
    foreach (IRGBDevice device in e.Added)
        Console.WriteLine($"Added {device.DeviceInfo.DeviceName}");

    foreach (IRGBDevice device in e.Removed)
        Console.WriteLine($"Removed {device.DeviceInfo.DeviceName}");
};

// One handler for all devices of the provider, including the ones plugged in later
MyDeviceProvider provider = new();
provider.DeviceConnectionChanged += (_, e) => Console.WriteLine($"{e.Device.DeviceInfo.DeviceName}: {e.NewState} ({e.Reason})");
await surface.AddProviderAsync(provider);
```

## Rendering
Groups, brushes, gradients and textures are part of the [RGB.NET.Rendering](https://www.nuget.org/packages/RGB.NET.Rendering)-package.  
Without it the colors can be set by a renderer of your own, which is called once per frame:
```csharp
public sealed class RedRenderer : ISurfaceRenderer
{
    public int Order => 0;

    public void Render(in FrameContext context)
    {
        foreach (IRGBDevice device in context.Devices)
            context.GetColors(device).Fill(Color.FromRgb(255, 0, 0));
    }
}

surface.AddRenderer(new RedRenderer());
```

## Logging
The surface, the update triggers and the providers take an optional `ILoggerFactory` (Microsoft.Extensions.Logging).
```csharp
await using RGBSurface surface = new(loggerFactory: loggerFactory);
await surface.AddProviderAsync(new MyDeviceProvider(loggerFactory: loggerFactory));
```

## Metrics
RGB.NET reports metrics through the meter `RGB.NET` (`RGBNetMetrics.METER_NAME`). Measurements are only taken while a listener is attached, durations are in seconds.

| Instrument | Kind | Unit | Tags |
|---|---|---|---|
| rgbnet.frame.duration | Histogram | s | |
| rgbnet.render.duration | Histogram | s | renderer |
| rgbnet.render.failures | Counter | {failure} | renderer |
| rgbnet.frames.skipped | Counter | {frame} | trigger |
| rgbnet.device.writes | Counter | {write} | provider, device |
| rgbnet.device.write.duration | Histogram | s | provider, device |
| rgbnet.device.write.failures | Counter | {failure} | provider, device, result |
| rgbnet.device.leds.sent | Counter | {led} | provider, device |
| rgbnet.device.connection.changes | Counter | {change} | provider, device, reason |

Watch them live with `dotnet-counters monitor -n <your app> --counters RGB.NET`, or collect them with OpenTelemetry:
```csharp
builder.Services.AddOpenTelemetry()
                .WithMetrics(metrics => metrics.AddMeter(RGBNetMetrics.METER_NAME));
```
