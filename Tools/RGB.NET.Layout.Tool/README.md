[RGB.NET](https://github.com/DarthAffe/RGB.NET) Layout-Tool.

`rgbnet-layout` checks, converts and inspects RGB.NET device layouts.

## Installation
```
dotnet tool install -g RGB.NET.Layout.Tool
```

## Commands
- `rgbnet-layout check <files> [--json]` checks layouts for errors and likely mistakes like overlapping LEDs, unknown LED ids or missing images. Exits with 1 if there are errors.
- `rgbnet-layout inspect <file> [--variant ISO]` lists the LEDs with their resolved position, size and shape in mm.
- `rgbnet-layout ids [filter] [--all]` lists the LED ids a layout can use.
- `rgbnet-layout schema [-o file]` writes the JSON schema of the layout format.
- `rgbnet-layout convert <files> [-o directory] [--force]` converts layouts of the deprecated XML format to JSON.
  Images in the custom data become images of the layout and files like `K95-ANSI.xml` and `K95-ISO.xml` are merged into one layout with variants.
