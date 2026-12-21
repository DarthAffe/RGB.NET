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

If the device has a USB id (Razer, Logitech, SteelSeries, PlayStation, PicoPi and Dynamic Lighting), a JSON layout in the same directory that lists it in `usbIds` comes first.
This tells variants with the same model name apart.
If there is no file for the model, a JSON layout in the same directory that lists the model in `models` is used, so one file can serve several models.
Layouts in the deprecated XML format are logged once (event 4001) and can be converted with `rgbnet-layout convert`.

Resolvers can be combined, the first one finding a layout wins. With a `DeviceIdLayoutResolver` a single device can use a layout of its own:
```csharp
DeviceIdLayoutResolver perDevice = new();
perDevice.Set(device.Id, DeviceLayoutSerializer.Load("my-keyboard.json"));

options.UseLayouts(new CompositeLayoutResolver(perDevice, new FileSystemLayoutResolver("Layouts")));
```

By default LEDs the device doesn't have are skipped. `LayoutApplyOptions.CreateMissingLeds` and `LayoutApplyOptions.RemoveExcessLeds` make the device match the layout exactly.  
Keyboards get the variant of their physical layout (ANSI, ISO, …) if the layout has one.  
A layout can also be applied by hand with `layout.ApplyTo(device)`.

## Loading and Saving
```csharp
DeviceLayout layout = DeviceLayoutSerializer.Load("keyboard.json");
DeviceLayoutSerializer.Save(layout, "keyboard-copy.json");

if (!DeviceLayoutSerializer.TryLoad("keyboard.json", out DeviceLayout? loaded, out LayoutError? error))
    Console.WriteLine(error);
```

Invalid files throw a `LayoutException` that contains the file, line and position of the problem.

`Load` reads JSON layouts and the deprecated XML layouts, the format is detected from the content. `Save` always writes JSON, so an XML layout is converted by loading and saving it.

## File Format
Layouts are JSON files, comments and trailing commas are allowed:
```jsonc
{
  "$schema": "https://raw.githubusercontent.com/DarthAffe/RGB.NET/master/RGB.NET.Layout/DeviceLayout.v2.schema.json",
  "format": 2,
  "name": "My Keyboard",
  "type": "Keyboard",
  "vendor": "My Vendor",
  "model": "My Keyboard",
  "usbIds": [ "1234:5678" ],
  "w": 440,
  "h": 150,
  "leds": [
    { "id": "Keyboard_Escape", "x": 5, "y": 5 },
    // Keys of a row follow each other, gaps and widths in units of a standard key (19.05 mm)
    { "row": { "x": "1.25u", "y": 5 }, "leds": [ { "id": "Keyboard_F1", "gap": "1u" }, "Keyboard_F2", "Keyboard_F3", "Keyboard_F4" ] },
    { "ring": { "x": 420, "y": 20, "radius": 10 }, "first": "Keyboard_Custom1", "count": 8, "w": 3, "h": 3, "shape": "Circle" }
  ],
  "variants": {
    // ISO keyboards have this key in addition
    "ISO": { "leds": [ { "id": "Keyboard_NonUsBackslash", "x": 5, "y": 100 } ] }
  }
}
```

- A number is mm, a string like `"1.5u"` is in units of `unit` (19.05 mm by default).
- LEDs are single LEDs at a position or groups: rows, columns, grids and rings, listed by id or numbered with `first` and `count`.
- The shape of the device and its LEDs is `Rectangle`, `Circle` or an SVG path.
- `image` and `images` of the device and its LEDs are for apps, `data` holds any JSON for apps. It is available as a `JsonElement` in `layout.CustomData`.
  Images per language use the names of `IKeyboardDeviceInfo.LogicalLayout`, so apps find the legends of a keyboard by its logical layout.
- `usbIds` lists the USB vendor and product ids of the devices the layout fits, as `"VVVV:PPPP"` in hex.
- `variants` change the LEDs for keyboards with a specific physical layout, one file covers ANSI and ISO. A variant with an `image` or `images` replaces those of the device.
- Loading is strict: typos are errors with a suggestion. LED ids this version doesn't know are skipped, so newer layouts keep loading.
- LED ids ignore the case. `LedIdNames.TryGet` reads them the same way for other files.

The format is described in [format.md](https://github.com/DarthAffe/RGB.NET/blob/master/Tools/RGB.NET.Layout.Authoring/Skill/rgbnet-layout/references/format.md)
and by the schema [DeviceLayout.v2.schema.json](https://github.com/DarthAffe/RGB.NET/blob/master/RGB.NET.Layout/DeviceLayout.v2.schema.json), editors use it for completion.

## Creating Layouts
The [layout editor](https://darthaffe.github.io/RGB.NET/) creates and edits layouts in the browser: it opens JSON and XML layouts and KLE keyboards,
shows them with their images and problems, and has a source view and a prompt for AI chats.
See its [README](https://github.com/DarthAffe/RGB.NET/blob/master/Tools/RGB.NET.Layout.WebEditor/README.md).

The [rgbnet-layout](https://www.nuget.org/packages/RGB.NET.Layout.Tool) tool creates, checks and draws layouts:
```
dotnet tool install -g RGB.NET.Layout.Tool

rgbnet-layout new keyboard --vendor "My Vendor" --model "My Keyboard"
rgbnet-layout check "My Keyboard.json"
rgbnet-layout render "My Keyboard.json"
```
It starts from presets for keyboards, mice, strips, fans and matrices, imports keyboards from [keyboard-layout-editor.com](http://www.keyboard-layout-editor.com) and converts XML layouts.

AI agents can write layouts as well: `rgbnet-layout skill .claude/skills` installs the guide as an agent skill, `rgbnet-layout guide` prints it
and `rgbnet-layout mcp` runs the tool as an MCP server for agents that use it through tools.
The agent then follows the same steps: start from a preset, edit, check and look at the rendered image.

## XML Layouts
Layouts used to be XML files. They are deprecated, but still loaded: positions that refer to the previous LED, units, and custom data as an `XElement` in `layout.CustomData`.
`rgbnet-layout convert` turns them into JSON layouts, images in the custom data become `image` and `images` and files of different physical layouts like `Model-ANSI.xml` and `Model-ISO.xml` become one layout with variants.
Apps that load XML layouts themselves convert the images of a single layout with `LegacyLayoutConverter`, a JSON layout is returned with its images unchanged:
```csharp
DeviceLayout layout = LegacyLayoutConverter.Convert(DeviceLayoutSerializer.Load("K95.xml"));
```
The old format is described by [DeviceLayout.xsd](https://github.com/DarthAffe/RGB.NET/blob/master/RGB.NET.Layout/DeviceLayout.xsd).
