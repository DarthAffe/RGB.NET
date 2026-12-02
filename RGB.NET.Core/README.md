[RGB.NET](https://github.com/DarthAffe/RGB.NET) Core-Package.

Required to use RGB.NET

## Getting Started
```csharp
// Create a surface - this is where all devices belongs too
RGBSurface surface = new RGBSurface();

// Load your devices - check out the RGB.NET.Devices-packages for more information
// TODO: Load device-providers

// Automatically align devices to not overlap - you can ofc also move them by hand
surface.AlignDevices();

// Register an update-trigger
surface.RegisterUpdateTrigger(new TimerUpdateTrigger());
```

## Basic Rendering
```csharp
// Create a led-group containing all leds on the surface
ILedGroup allLeds = new ListLedGroup(surface, surface.Leds);

// Create a rainbow gradient
RainbowGradient rainbow = new RainbowGradient();

// Animate the gradient to steadily move
rainbow.AddDecorator(new MoveGradientDecorator());

// Create a texture rendering that gradient
ITexture texture = new ConicalGradientTexture(rainbow);

// Create a brush rendering the texture and assign it to the group
allLeds.Brush = new TextureBrush(texture);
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
| rgbnet.device.write.duration | Histogram | s | provider |
| rgbnet.device.write.failures | Counter | {failure} | provider, device, result |
| rgbnet.device.leds.sent | Counter | {led} | provider |
| rgbnet.device.connection.changes | Counter | {change} | provider, reason |

Watch them live with `dotnet-counters monitor -n <your app> --counters RGB.NET`, or collect them with OpenTelemetry:
```csharp
builder.Services.AddOpenTelemetry()
                .WithMetrics(metrics => metrics.AddMeter(RGBNetMetrics.METER_NAME));
```