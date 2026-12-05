[RGB.NET](https://github.com/DarthAffe/RGB.NET) Layout-Tool.

`rgbnet-layout` creates, checks, converts, inspects and renders RGB.NET device layouts.

## Installation
```
dotnet tool install -g RGB.NET.Layout.Tool
```

## Commands
- `rgbnet-layout new [preset] [--model K1] [--vendor Name] [-o file] [--force]` creates a layout from a preset: `keyboard` (full-size), `keyboard-tkl`, `keyboard-60`,
  `mouse`, `strip`, `fan`, `matrix` or `generic`. The keyboards have an ISO variant, comments in the layout describe how to fit it to the device.
  Without a preset the presets are listed.
- `rgbnet-layout check <files> [--json]` checks layouts for errors and likely mistakes like overlapping LEDs, unknown LED ids or missing images. Exits with 1 if there are errors.
- `rgbnet-layout inspect <file> [--variant ISO]` lists the LEDs with their resolved position, size and shape in mm.
- `rgbnet-layout render <file> [-o file.png|file.svg] [--variant ISO] [--scale 4] [--no-labels] [--no-images]` draws the layout as an image to look at:
  the device, its image, the LEDs by shape and their ids. LEDs with problems are red and the problems are listed like by `check`.
- `rgbnet-layout ids [filter] [--all]` lists the LED ids a layout can use.
- `rgbnet-layout schema [-o file]` writes the JSON schema of the layout format.
- `rgbnet-layout convert <files> [-o directory] [--force]` converts layouts of the deprecated XML format to JSON.
  Images in the custom data become images of the layout and files like `K95-ANSI.xml` and `K95-ISO.xml` are merged into one layout with variants.
- `rgbnet-layout convert --from kle <files> [--model K1] [--vendor Name] [--map legends.json] [-o directory] [--force]` converts keyboards from
  [keyboard-layout-editor.com](http://www.keyboard-layout-editor.com), the downloaded JSON or the raw data. The legends become LED ids, like `Esc` is `Keyboard_Escape`,
  a legend can be a LED id as well. Unknown legends become `Keyboard_Custom` LEDs with a warning, `--map` maps them: `{ "Fn": "Keyboard_Function" }`.
  Keys like the ISO enter get a shape, rotated keys are placed unrotated.

## Third-party
The labels of `render` use [Roboto Condensed](https://github.com/googlefonts/RobotoCondensed), licensed under the [SIL Open Font License 1.1](Fonts/OFL.txt).
