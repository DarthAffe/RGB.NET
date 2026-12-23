# The layout format

A layout is a JSON file. Comments (`//` and `/* */`) and trailing commas are allowed.
`rgbnet-layout schema` writes the JSON schema, every property there has a description.

```jsonc
{
  "$schema": "https://raw.githubusercontent.com/DarthAffe/RGB.NET/master/RGB.NET.Layout/DeviceLayout.v2.schema.json",
  "format": 2,
  "name": "Vendor K1",
  "type": "Keyboard",
  "vendor": "Vendor",
  "model": "K1",
  "w": 120,
  "h": "2u",
  "leds": [
    { "id": "Keyboard_Escape", "x": "0.5u", "y": "0.5u" },
    { "row": { "x": "2u", "y": "0.5u" }, "leds": [ "Keyboard_F1", "Keyboard_F2", { "id": "Keyboard_F3", "gap": "0.25u", "w": "1.5u" } ] }
  ]
}
```

## Lengths
- A number is mm: `12.5`.
- A string with `u` is units: `"1.5u"`. The unit is set by `unit` and is 19.05 mm by default, the size of a standard key.
  Horizontal values (`x`, `w`, gaps in rows, `radius`) use the width of the unit, vertical values (`y`, `h`, gaps in columns) its height.
- Positions and gaps can be negative, sizes cannot.
- 0,0 is the top left corner of the device, x grows to the right and y down. `x` and `y` of a LED are its top left corner.

## The device
| Property | Value |
|---|---|
| `$schema` | The URL of the schema, for editors. |
| `format` | Required, always `2`. A newer format is an error that asks to update RGB.NET. |
| `name`, `description`, `author` | Texts about the layout. |
| `vendor` | The vendor of the device. |
| `model` | The model as RGB.NET reports it. Layout files are named after it. |
| `models` | Other models the layout fits, like `[ "K1 Wireless" ]`. The file-system resolver finds the layout for them too. |
| `usbIds` | The USB ids of the devices the layout fits, vendor and product id with 4 hex digits each, like `[ "1532:0257" ]`. The file-system resolver prefers a layout listing the USB id of a device over the file of its model. Only some providers know the USB id. |
| `type` | The device type, or an array of types for a combined device: `Keyboard`, `Mouse`, `Headset`, `Mousepad`, `LedStripe`, `LedMatrix`, `Mainboard`, `GraphicsCard`, `DRAM`, `HeadsetStand`, `Keypad`, `Fan`, `Speaker`, `Cooler`, `Monitor`, `LedController`, `GameController`, `Chassis`, `Furniture`, `Wearable`, `Art` or `Unknown`. |
| `w`, `h` | The size of the device. Without them the layout doesn't change the size of the device. |
| `unit` | The size of `"1u"` in mm, a number or `[width, height]`. Defaults to 19.05. |
| `shape` | The outline of the device, see shapes. Defaults to `Rectangle`. |
| `image` | The path of an image of the device, relative to the layout file. |
| `images` | More images by a name the app chooses, like `{ "White": "K1_White.png" }`. |
| `data` | Any JSON for apps, RGB.NET doesn't read it. |
| `leds` | The LEDs, see below. |
| `variants` | Changes for keyboards with a specific physical layout, see below. |

## LEDs
Every entry of `leds` is one of five kinds: a single LED with `id`, or a group with `row`, `column`, `grid` or `ring`.
LEDs are 1u x 1u and rectangles unless they say otherwise. Every LED id is used once.

LED ids are the names of the LedIds of RGB.NET, `rgbnet-layout ids` lists them.
An id this version of RGB.NET doesn't know is no error, so layouts keep loading on older versions, but such a LED is skipped and `check` warns about it.

### Single LED
`id`, `x` and `y` are required. `w`, `h`, `shape`, `image`, `images` and `data` are optional.

```jsonc
{ "id": "Logo", "x": 50, "y": 4, "w": 20, "h": 8, "shape": "Circle", "image": "Logo.png", "data": { "Zone": 2 } }
```

### Row and column
A `row` places its LEDs from left to right, aligned at the top. A `column` places them from top to bottom, aligned at the left.
The header has the position of the first LED. Each LED starts where the one before it ends, plus the gap.

- The LEDs are listed in `leds` as ids or as objects with `id` and own values: `gap`, `w`, `h`, `shape`, `image`, `images` and `data`.
- `w`, `h` and `shape` of the group are the defaults for its LEDs.
- `gap` of the group is the space between two LEDs. The `gap` of a LED is the space before it instead, for the first LED the space after the start of the group.
- LEDs of a row can be of different heights, they are aligned at the top: a 2u high numpad plus reaches into the next row.

```jsonc
{
  "row": { "x": "0.5u", "y": "2u" },
  "leds": [
    "Keyboard_GraveAccentAndTilde", "Keyboard_1", "Keyboard_2",
    { "id": "Keyboard_Backspace", "w": "2u" },
    { "id": "Keyboard_Insert", "gap": "0.25u" },
    { "id": "Keyboard_NumPlus", "gap": "0.25u", "h": "2u" }
  ]
},
{ "column": { "x": -12, "y": 0 }, "leds": [ "Keyboard_Programmable1", "Keyboard_Programmable2" ], "w": 10, "h": 10, "gap": 2 }
```

### Numbered LEDs: first and count
Instead of `leds` every group can number its LEDs: `first` is the id of the first LED and `count` the number of LEDs.
The number at the end of `first` is counted up: `"first": "LedStripe5", "count": 3` is LedStripe5, LedStripe6 and LedStripe7.
`first` has to be an id that ends with a number. Counting past the last id of that kind is an error.

```jsonc
{ "row": { "x": 2.5, "y": 2.5 }, "first": "LedStripe1", "count": 30, "w": 5, "h": 5, "gap": 5 }
```

### Grid
A `grid` places its LEDs in cells, each LED at the top left corner of its cell.
- The header has `x` and `y` of the first cell, the number of `columns` and `rows`,
  the `pitch` (the distance from one cell to the next, a length or `[x, y]`, defaults to the LED size so the LEDs touch) and the `order`.
- `order` is the order the LEDs fill the cells: `Rows` (row by row, left to right, the default), `Columns` (column by column, top to bottom),
  `SnakeRows` and `SnakeColumns` (every second row right to left, or every second column bottom to top), like a wired LED matrix.
- With `first` the `count` is optional, the grid is filled. `leds` lists the LEDs as ids or objects with `id`, `w`, `h`, `shape`, `image`, `images` and `data`.
  A grid has no gap, the pitch is the distance.

```jsonc
{ "grid": { "x": 1, "y": 1, "columns": 8, "rows": 8, "pitch": 10, "order": "SnakeRows" }, "first": "LedMatrix1", "w": 8, "h": 8 }
```

### Ring
A `ring` spreads its LEDs over a circle or an arc, each LED centered on its point.
- The header has the center (`x`, `y`) and the `radius` to the center of the LEDs (units use the width of the unit).
- `start` is the angle of the first LED in degrees, 0 is at the top and 90 at the right. Defaults to 0.
- `span` is the angle the LEDs are spread over, defaults to 360. On a full ring the LEDs are spread evenly, on an arc the first LED is at `start` and the last one at its end.
- `direction` is `Clockwise` (the default) or `Counterclockwise`.
- The LEDs are listed like in a grid, or numbered with `first` and `count`.

```jsonc
{ "ring": { "x": 60, "y": 60, "radius": 50, "start": 15, "span": 330, "direction": "Counterclockwise" }, "first": "Fan1", "count": 12, "w": 8, "h": 8, "shape": "Circle" }
```

## Shapes
`shape` is `Rectangle` (the default), `Circle` (an ellipse in the box of the LED) or an SVG path.
The path is in 0..1 of the box and scaled to the size of the LED or device: `M0,0 L1,0 L1,1 L0,1 Z` is the full box.
It is SVG path data with the commands `M L H V C S Q T A Z` (lower case is relative). RGB.NET keeps it for apps to draw, `check` reports paths it cannot read.
- A point in mm becomes a point of the path by subtracting `x` and `y` of the LED and dividing by `w` and `h`.
- A path can have more parts, each starting with `M`. That is one LED lighting up in more places, like the two light bars of one zone:
  `"shape": "M0,0 L0.1,0 L0.1,1 L0,1 Z M0.9,0 L1,0 L1,1 L0.9,1 Z"` is a bar on the left and one on the right of the box.

The ISO enter is 1.5u x 2u, the lower part is 0.25u narrower on the left:

```jsonc
{ "id": "Keyboard_Enter", "x": "14u", "y": "3u", "w": "1.5u", "h": "2u", "shape": "M0,0 L1,0 L1,1 L0.166667,1 L0.166667,0.5 L0,0.5 Z" }
```

## Images and data
`image` and `images` exist for the device and for every LED, for example the legend of a key. RGB.NET doesn't draw them, apps do.
Legends per language in `images` use the logical layout names keyboards report: `US` (US international), `NA` (North America), `EU`, `UK`, `BE`, `BR`, `CH`, `CN`, `DE`, `ES`, `FR`, `IT`, `ND` (Nordic), `RU`, `JP`, `KR`, `TW` and `MEX`.
Paths are relative to the layout file, `check` warns about images that don't exist. Absolute paths are not opened by `check` and `render`, only reported.
`data` holds any JSON for apps and is the only place where unknown properties are allowed.

## Variants
Keyboards are sold with different physical layouts. `variants` has the changes for each of them by name: `ANSI`, `ISO`, `JIS`, `ABNT` or `KS`.
A keyboard reporting one of these layouts gets the base LEDs with the changes of its variant, all others get the base LEDs.
Put the most common layout in the base, usually ANSI. A keyboard sold with one physical layout only needs no variants, its keys are the base.

- `remove` lists base LEDs the variant doesn't have. They are removed first.
- `leds` are entries like in the base. A LED with the id of a base LED replaces it, other LEDs are added. Groups work too.
- The entries of a variant are placed on their own, the base is not placed again: a replaced LED doesn't move the LEDs after it in its base row.
  A row in a variant places only the LEDs listed in it.
- A variant can only remove LEDs of the base and cannot remove and define the same LED.
- `image` and `images` of a variant replace the image and the images of the device, like a photo of the ISO model. Without them the variant shows the ones of the device.

```jsonc
{
  "format": 2,
  "type": "Keyboard",
  "leds": [
    { "row": { "x": "13.5u", "y": "3u" }, "leds": [ { "id": "Keyboard_Backslash", "w": "1.5u" } ] },
    { "row": { "x": "12.75u", "y": "4u" }, "leds": [ { "id": "Keyboard_Enter", "w": "2.25u" } ] }
  ],
  "variants": {
    "ISO": {
      "remove": [ "Keyboard_Backslash" ],
      "leds": [
        { "id": "Keyboard_Enter", "x": "13.5u", "y": "3u", "w": "1.5u", "h": "2u", "shape": "M0,0 L1,0 L1,1 L0.166667,1 L0.166667,0.5 L0,0.5 Z" },
        { "id": "Keyboard_NonUsTilde", "x": "12.75u", "y": "4u" }
      ]
    }
  }
}
```

`rgbnet-layout inspect Model.json --variant ISO` and `rgbnet-layout render Model.json --variant ISO` show a variant as it is applied.

## Errors
Loading is strict: an unknown property, a missing value, a wrong type or an id used twice is an error with the line and position
and a suggestion for typos, like `Model.json(12,51): error: Unknown property 'width' in a LED entry. Did you mean 'w'?`.
Names and keywords are case sensitive, LED ids are not.
`check` adds warnings for things that load but are probably wrong: unknown LED ids, overlapping LEDs, LEDs outside the device, LEDs without a size,
paths that cannot be read and missing images.
It checks the base and every variant as it is applied. Overlaps are found by the shapes of the LEDs, a LED is outside the device if its box is outside `w` and `h`.

## The old XML format
Layouts used to be XML files. RGB.NET still reads them, but they are deprecated: `rgbnet-layout convert Model.xml` converts them.
Images in the custom data become `image` and `images`, and files like `Model-ANSI.xml` and `Model-ISO.xml` are merged into one layout with variants.
A device image that differs between them becomes the `image` of the variant.
