[RGB.NET](https://github.com/DarthAffe/RGB.NET) Layout-Package.

Required to use the RGB.NET-Layout-System.

Layouts describe the size of a device and the position, size and shape of its LEDs. Not every SDK provides them, but rendering looks a lot better with them.

## Usage
Layouts are applied to the devices of a provider before they're attached to the surface:
```csharp
// Looks for <root>/<Manufacturer>/<DeviceType>/<Model>.json, then .xml
FileSystemLayoutResolver resolver = new("Layouts");

await surface.AddProviderAsync(provider, options => options.UseLayouts(resolver));
```

If there is no file for the model, a JSON layout in the same directory that lists the model in `models` is used, so one file can serve several models.
Layouts in the deprecated XML format are logged once (event 4001) and can be converted with `rgbnet-layout convert`.

Resolvers can be combined, the first one finding a layout wins. With a `DeviceIdLayoutResolver` a single device can use a layout of its own:
```csharp
DeviceIdLayoutResolver perDevice = new();
perDevice.Set(device.Id, DeviceLayoutSerializer.Load("my-keyboard.json"));

options.UseLayouts(new CompositeLayoutResolver(perDevice, new FileSystemLayoutResolver("Layouts")));
```

By default LEDs the device doesn't have are skipped. `LayoutApplyOptions.CreateMissingLeds` and `LayoutApplyOptions.RemoveExcessLeds` make the device match the layout exactly.  
A layout can also be applied by hand with `layout.ApplyTo(device)`.

## Loading and Saving
```csharp
DeviceLayout layout = DeviceLayoutSerializer.Load("keyboard.json");
DeviceLayoutSerializer.Save(layout, "keyboard-copy.json");

if (!DeviceLayoutSerializer.TryLoad("keyboard.json", out DeviceLayout? loaded, out LayoutError? error))
    Console.WriteLine(error);
```

Invalid files throw a `LayoutException` that contains the file, line and position of the problem.

`Load` reads JSON layouts and the deprecated XML layouts, the format is detected from the content. `Save` always writes JSON, so an XML layout is converted by loading and saving it. JSON layouts are described by the schema [DeviceLayout.schema.json](https://github.com/DarthAffe/RGB.NET/blob/master/RGB.NET.Layout/DeviceLayout.schema.json).

## File Format
```xml
<Device>
  <Name>My Keyboard</Name>
  <Type>Keyboard</Type>
  <Vendor>My Vendor</Vendor>
  <Model>My Keyboard</Model>
  <Width>440</Width>
  <Height>150</Height>
  <LedUnitWidth>19</LedUnitWidth>
  <LedUnitHeight>19</LedUnitHeight>
  <Leds>
    <Led Id="Keyboard_Escape">
      <X>5</X>
      <Y>5</Y>
    </Led>
    <Led Id="Keyboard_F1">
      <X>+19</X>
    </Led>
    <Led Id="Keyboard_F2" />
  </Leds>
</Device>
```

Sizes and positions of the device and its LEDs are in mm.
- LED sizes are given in mm (`12mm`) or in units of `LedUnitWidth`/`LedUnitHeight` (`1.5`). Without a size an LED is one unit big.
- LED positions are absolute or relative to the previous LED: `+n` places the LED after it, `-n` before it, `~n` aligns both ends and `=` keeps its position. The optional n is a gap in mm.
  Without `X` the LED is placed right after the previous one, without `Y` it stays in the same row.
- The `Shape` of an LED is `Rectangle`, `Circle` or custom vector data.
- Custom data of devices and LEDs can be stored in `CustomData`-elements. It is available as an `XElement` in `layout.CustomData`.

The format is described by the schema [DeviceLayout.xsd](https://github.com/DarthAffe/RGB.NET/blob/master/RGB.NET.Layout/DeviceLayout.xsd).

The layout editor in the [samples](https://github.com/DarthAffe/RGB.NET/tree/master/Samples) creates and edits layouts visually.
