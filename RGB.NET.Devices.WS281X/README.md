[RGB.NET](https://github.com/DarthAffe/RGB.NET) Device-Provider-Package for RGB.NET-Devices based on Arduino or ESP8266.

To create your own Arduino/ESP8266 based controller check the Sketches at [https://github.com/DarthAffe/RGB.NET/tree/master/RGB.NET.Devices.WS281X/Sketches](https://github.com/DarthAffe/RGB.NET/tree/master/RGB.NET.Devices.WS281X/Sketches)

> If you start a new project it's recommended to use the Raspberry Pi Pico due to it's better performance and lower cost. Check the `RGB.NET.Devices.PicoPi`-package.

> This provider does not work with WLED. If you want to use that check the `RGB.NET.Devices.WLED`-package.

## Usage
This provider does not load anything by default and requires the controllers to be configured in the options.

```csharp
WS281XDeviceProviderOptions options = new()
{
    DeviceDefinitions = [new ArduinoWS281XDeviceDefinition("COM3"),
                         new NodeMCUWS281XDeviceDefinition("ledcontroller.local")]
};

await surface.AddProviderAsync(new WS281XDeviceProvider(options));
```

Every channel of a controller is loaded as a LED-stripe. Arduino and NodeMCU controllers report their channels, the stripes of a Bitwizard controller are configured in its definition:

```csharp
new BitwizardWS281XDeviceDefinition("COM4", 115200, (0, 60), (1, 30))
```

You can also override the manufacturer and model in the definition.

The controllers are checked every `DeviceWatchOptions.PollInterval`, so controllers that are unplugged or switched off are disconnected and connected again once they are back.  
Arduino and NodeMCU controllers support up to 255 LEDs per channel, as the sketches do.  
`ConnectTimeout` in the options is the time an Arduino may take to answer after its port was opened. Most Arduinos restart at that point, so it includes their boot time.  
NodeMCU controllers switch their LEDs off when the provider stops.

# Required SDK
This provider does not require an additional SDK.
