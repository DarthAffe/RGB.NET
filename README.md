# RGB.NET
[![GitHub release (latest by date)](https://img.shields.io/github/v/release/DarthAffe/RGB.NET?style=for-the-badge)](https://github.com/DarthAffe/RGB.NET/releases)
[![Nuget](https://img.shields.io/nuget/v/RGB.NET.Core?style=for-the-badge)](https://www.nuget.org/packages?q=rgb.net)
[![GitHub](https://img.shields.io/github/license/DarthAffe/RGB.NET?style=for-the-badge)](https://github.com/DarthAffe/RGB.NET/blob/master/LICENSE)
[![GitHub Repo stars](https://img.shields.io/github/stars/DarthAffe/RGB.NET?style=for-the-badge)](https://github.com/DarthAffe/RGB.NET/stargazers)
[![Discord](https://img.shields.io/discord/366163308941934592?logo=discord&logoColor=white&style=for-the-badge)](https://discord.gg/9kytURv) 

> **IMPORTANT NOTE**   
This is a library to integrate RGB-devices into your own application. Apart from the tools to create device layouts it does not contain any executables!   
If you're looking for a full blown software solution to manage your RGB-devices, take a look at [Artemis](https://artemis-rgb.com/).

## Getting Started
### Setup
1. Add the [RGB.NET.Core](https://www.nuget.org/packages/RGB.NET.Core), [RGB.NET.Rendering](https://www.nuget.org/packages/RGB.NET.Rendering) and [Devices](https://www.nuget.org/packages?q=rgb.net.Devices)-Nugets for all devices you want to use.
2. For some of the vendors SDK-libraries are needed. Check the contained Readmes for more information in that case.
3. Create a new `RGBSurface`.
```csharp
await using RGBSurface surface = new();
```

4. Add the providers for all devices you want to use. For example:
```csharp
ProviderStartResult result = await surface.AddProviderAsync(new CorsairDeviceProvider());
```
The provider is started and its devices are attached to the surface. Devices plugged in later are attached as well, unplugged ones are kept and used again once they return.  
The result tells if the provider is ready and which problems it ran into, like a missing SDK. A provider that can't connect yet keeps retrying in the background.  
The surface owns the provider and disposes it together with itself. (Set `options => options.OwnsProvider = false` if the provider is used longer than the surface.)
> The `CorsairDeviceProvider` used in the examples is Windows only, like most providers using a vendor SDK.  
> Some providers need definitions of the devices before they can find them. (For example the `WS281XDeviceProvider` needs the serial ports of the controllers.)

5. Start updating the surface. In most cases the built-in timer is preferable, but you can also call `surface.Update()` yourself or add your own `IUpdateTrigger`.
```csharp
surface.StartUpdating(updatesPerSecond: 60);
```

6. *This step is optional but recommended.* For rendering the location of each LED on the surface can be important. Since not all SDKs provide useful layout-information you might want to add layouts to your devices with the [RGB.NET.Layout](https://www.nuget.org/packages/RGB.NET.Layout)-package.
Layouts are created with the [layout editor](https://darthaffe.github.io/RGB.NET/) in the browser or the [rgbnet-layout](https://www.nuget.org/packages/RGB.NET.Layout.Tool) tool.
Same goes for the location of the device on the surface. If you don't care about the exact location of the devices you can use:
```csharp
surface.AlignDevices();
```
This only places the devices attached at that time. To place devices plugged in later as well, call it again when the devices change, or set the location of a device in `ProviderAttachOptions.DeviceAdding` before it is attached.
```csharp
surface.DevicesChanged += (_, _) => surface.AlignDevices();
```

The basic setup is now complete and you can start setting up your rendering.

### Basic Rendering
As an example we'll add a moving rainbow over all devices on the surface.
1. Create a led-group containing all leds on the surface (also the ones of devices attached later)
```csharp
SurfaceLedGroup allLeds = new(surface);
``` 

2. Create a rainbow-gradient.
```csharp
RainbowGradient rainbow = new();
```

3. Add a decorator to the gradient to make it move. (Decorators change gradients or brushes on every frame)
```csharp
rainbow.AddDecorator(new MoveGradientDecorator());
```

4. Create a texture drawing the gradient (it's stretched over the LEDs of the group)
```csharp
ITexture texture = new ConicalGradientTexture(rainbow);
```

5. Add a brush rendering the texture to the led-group
```csharp
allLeds.Brush = new TextureBrush(texture);
```

### Full example
```csharp
await using RGBSurface surface = new();
surface.DevicesChanged += (_, _) => surface.AlignDevices();
await surface.AddProviderAsync(new CorsairDeviceProvider());

RainbowGradient rainbow = new();
rainbow.AddDecorator(new MoveGradientDecorator());

SurfaceLedGroup allLeds = new(surface) { Brush = new TextureBrush(new ConicalGradientTexture(rainbow)) };

surface.StartUpdating(updatesPerSecond: 60);

// The surface and the provider are disposed when the app leaves the scope
Console.WriteLine("Press enter to exit.");
Console.ReadLine();
```

### Dependency Injection
Apps using the .NET Generic Host can add RGB.NET with the [RGB.NET.Hosting](https://www.nuget.org/packages/RGB.NET.Hosting)-package. The providers are started and stopped together with the host:
```csharp
builder.Services.AddRgbNet(rgb => rgb
    .AddProvider<CorsairDeviceProvider, CorsairDeviceProviderOptions>()
    .UpdatesPerSecond(60));
```

### Samples
The [Samples](https://github.com/DarthAffe/RGB.NET/tree/master/Samples) contain a console app listing the devices, an interactive playground, and a worker service and a WPF app using RGB.NET.Hosting.
