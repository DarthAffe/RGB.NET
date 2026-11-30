[RGB.NET](https://github.com/DarthAffe/RGB.NET) Device-Provider-Package for RGB.NET-Devices based on Arduino.

To create your own Arduino based controller check the Sketch at [https://github.com/DarthAffe/RGB.NET/tree/master/RGB.NET.Devices.WS281X/Sketches](https://github.com/DarthAffe/RGB.NET/tree/master/RGB.NET.Devices.WS281X/Sketches)

> If you start a new project it's recommended to use the Raspberry Pi Pico due to it's better performance and lower cost. Check the `RGB.NET.Devices.PicoPi`-package.

> For ESP8266 or ESP32 based controllers use WLED and the `RGB.NET.Devices.WLED`-package.

## Usage
This provider does not load anything by default and requires the controllers to be configured in the options.

```csharp
WS281XDeviceProviderOptions options = new()
{
    DeviceDefinitions = [new ArduinoWS281XDeviceDefinition("COM3")]
};

await surface.AddProviderAsync(new WS281XDeviceProvider(options));
```

Every channel of a controller is loaded as a LED-stripe. The controllers report their channels.  
You can also override the manufacturer and model in the definition.

The controllers are checked every `DeviceWatchOptions.PollInterval`, so controllers that are unplugged or switched off are disconnected and connected again once they are back.  
Arduino controllers support up to 255 LEDs per channel, as the sketch does.  
`ConnectTimeout` in the options is the time an Arduino may take to answer after its port was opened. Most Arduinos restart at that point, so it includes their boot time.

# Required SDK
This provider does not require an additional SDK.
