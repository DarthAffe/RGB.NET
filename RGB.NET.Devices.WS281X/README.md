[RGB.NET](https://github.com/DarthAffe/RGB.NET) Device-Provider-Package for RGB.NET-Devices based on Arduino.

To create your own Arduino based controller flash the sketch at [https://github.com/DarthAffe/RGB.NET/tree/master/RGB.NET.Devices.WS281X/Sketches/RGB.NET_Arduino](https://github.com/DarthAffe/RGB.NET/tree/master/RGB.NET.Devices.WS281X/Sketches/RGB.NET_Arduino).  
The LEDs and pins of the channels are set at the top of `RGB.NET_Arduino.ino`, the sketch needs the FastLED library.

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

Controllers that are unplugged or stop answering are disconnected and connected again once they are back.
They are looked for when devices are plugged in or out and every `DeviceWatchOptions.FallbackPollInterval`. A port that doesn't answer is opened again each time, which restarts most Arduinos.  
When the provider stops the LEDs are turned off.  
Up to 2048 LEDs per channel are supported, as far as the RAM of the Arduino allows.  
`ConnectTimeout` in the options is the time an Arduino may take to answer after its port was opened. Most Arduinos restart at that point, so it includes their boot time.

The sketch and the provider talk with protocol v2. An Arduino running the sketch of an older version is reported in the log and not used, flash the sketch that comes with your version of RGB.NET.

The sketch uses 500000 baud, `ArduinoWS281XDeviceDefinition` does as well. If you change it in the sketch, pass the same rate to the definition. Boards with native USB, like the Leonardo or Pro Micro, ignore the baud rate.  
Boards like the Uno or Nano restart when RGB.NET opens their port, so they take a moment to answer.

# Required SDK
This provider does not require an additional SDK.
