---
name: rgbnet-layout
description: Creates, converts, checks and fixes RGB.NET device layouts, the JSON files that give the LEDs of a keyboard, mouse, LED strip, fan or other RGB device their position, size and shape. Use it when a layout for RGB.NET (or an app using it, like Artemis) has to be written, fitted to a device, imported from keyboard-layout-editor.com (KLE) or converted from the old XML format.
compatibility: Needs the rgbnet-layout tool (dotnet tool install -g RGB.NET.Layout.Tool, .NET 10).
---

# RGB.NET device layouts

A layout describes a device: its size and the id, position, size and shape of every LED, in mm.
RGB.NET applies it to devices of the same model, so effects are drawn where the LEDs really are.

The tool `rgbnet-layout` does everything that needs exact numbers. Don't add up positions in your head:
`inspect` lists the resolved numbers and `render` draws the layout as an image to look at.

If the `rgbnet-layout` MCP server is connected (`rgbnet-layout mcp`), use its tools instead of the commands: `check`, `inspect`, `render`, `ids`, `new`, `convert` and `guide`
do the same and take the layout as a file or as text. `render` returns the image itself, there is no file to open.

## Workflow
1. **Gather the facts of the device.** Ask the user for what is missing, don't guess silently:
   - The vendor and model, exactly as RGB.NET reports them. The layout is found by the model.
   - The LED ids of the device. They are given by the RGB.NET device provider, not by the layout:
     keyboards use names like `Keyboard_Escape`, most other devices numbered ids like `Mouse1` or `LedStripe1` in the order the device reports its LEDs.
     `rgbnet-layout ids <filter>` lists the ids, like `rgbnet-layout ids mouse`.
   - The size of the device and where the LEDs are: measurements, a photo from above, a product drawing or a KLE layout of a keyboard.
     How to measure a photo is in [references/devices.md](references/devices.md), under Measuring. Measure, presets and references give typical values only.
2. **Start from something close to the device:**
   - `rgbnet-layout new` lists the presets (keyboards, mouse, strip, fan, matrix, generic),
     `rgbnet-layout new keyboard --vendor "Vendor" --model "Model"` creates one. The comments in it say what to change.
   - `rgbnet-layout convert --from kle keyboard.json --vendor "Vendor" --model "Model"` imports a keyboard from KLE.
   - `rgbnet-layout convert Model.xml` converts a layout of the deprecated XML format.
3. **Edit the layout** with the format in [references/format.md](references/format.md).
4. **Check it:** `rgbnet-layout check Model.json` until there are no errors. Fix the warnings unless they are intended. It checks the variants too.
5. **Look at it:** `rgbnet-layout render Model.json` writes `Model.render.png`, open the image and compare it with the device or photo.
   Are the LEDs where they are on the device, is something overlapping, missing or the wrong size? LEDs with problems are red.
   `--variant ISO` draws a variant of a keyboard, `--image photo.png` draws a photo of the device from above under the LEDs to see whether they sit where they light up.
6. **Compare numbers:** `rgbnet-layout inspect Model.json` lists every LED with x, y, w and h in mm.
7. Repeat from 3 until check is clean and the image matches the device.
   Then tell the user what you assumed, like sizes you estimated or ids you are not sure about.

## Rules
- A number is mm, a string like `"1.5u"` is in units of `unit` (19.05 mm by default, the size of a standard key).
  0,0 is the top left corner of the device, x grows to the right and y down.
- Every position follows from the entry itself and its group, nothing depends on the entry before it.
- Keyboards are rows of keys with widths in units. Strips, matrices and fans are generators: a row or column with `first` and `count`, a `grid` or a `ring`.
  Don't list such LEDs one by one.
- One file per model. A keyboard sold with ANSI and ISO keys is one file, the base has the ANSI keys and the `ISO` variant the differences.
- Every LED id once. Ids the device doesn't have are ignored when the layout is applied,
  LEDs of the device that are missing in the layout keep the position their provider gave them.
- Keep `"format": 2` and the `$schema` line, editors use the schema for completion.
- The file is named after the model, `Model.json`, `new` and `convert` name it like that.
  Apps using the default file-system resolver look for `<Manufacturer>/<DeviceType>/<Model>.json`, with the values RGB.NET reports for the device.
  Models sold in variants under the same name are told apart by `usbIds`, a layout in that directory listing the USB id of the device comes first.

## References
- [references/format.md](references/format.md) (`rgbnet-layout guide format`): the layout format with all properties.
- [references/keyboards.md](references/keyboards.md) (`rgbnet-layout guide keyboards`): key sizes and rows, ANSI, ISO, JIS, ABNT and KS, the KLE import and its legends.
- [references/devices.md](references/devices.md) (`rgbnet-layout guide devices`): mice, strips, fans, matrices and other devices, measuring from photos.
