# Mice, strips, fans and other devices

## LED ids
Devices other than keyboards mostly use numbered ids of their type: `Mouse1`, `Headset1`, `Mousepad1`, `LedStripe1`, `LedMatrix1`, `Mainboard1`, `GraphicsCard1`, `DRAM1`,
`HeadsetStand1`, `Keypad1`, `Fan1`, `Speaker1`, `Cooler1`, `Custom1`, … (`rgbnet-layout ids` lists them all).
The number is the order in which the device provider reports the LEDs: `LedStripe1` is the first LED on the data line, `Mouse1` is whatever the provider reports first.
The layout cannot change that, it only places the LEDs. If the order is not known, ask the user,
look at a layout of a similar model of the same vendor, or place the LEDs and let the user check them with an effect.

## Measuring
- The layout is the view of the side with the LEDs: from above for keyboards and mice, from the front for fans. For a mouse the front with the buttons is at the top.
- Product pages give the outer size of a device, use it for `w` and `h`. Mice are listed as length × width × height: `w` is the width, `h` the length.
- From a photo taken straight from above: the size of the device in mm divided by its size in pixels gives mm per pixel.
  Perspective makes photos at an angle inaccurate.
  - Measure in pixels and convert to mm: the outer edges of the device, the edges of the LEDs and, for keys, the pitch over many keys.
  - To read pixels, use an image library if there is one, otherwise anything that reads the colors of an image, like `System.Drawing` in PowerShell on Windows.
    Find edges by the change of brightness along a line, that is more exact than estimating from the look of the image.
- `rgbnet-layout render Model.json --image photo.png` draws the photo under the LEDs, stretched to the size of the device.
  It is the best check of a layout made from a photo: every LED has to sit on its key or light.
- A LED is the area that lights up, like a diffuser or a light bar, not the tiny LED chip behind it.
  A light bar that is one LED (one zone) is one large LED.
- A few mm off is fine, effects are much coarser. Correct ids and the order matter more.

## Mouse
Single LEDs for zones like the scroll wheel and logo, a `column` for LEDs along a side, the outline as a path `shape` of the device.
A zone that lights up in more places, like light bars on both sides, is one LED: its box covers all of them and its path has one part per place (see Shapes in the format).
See the preset `mouse` (`rgbnet-layout new mouse`).

```jsonc
{ "id": "Mouse1", "x": 29, "y": 14, "w": 8, "h": 16 },
{ "id": "Mouse2", "x": 21, "y": 78, "w": 24, "h": 24, "shape": "Circle" },
{ "column": { "x": 3, "y": 45 }, "first": "Mouse3", "count": 4, "w": 3, "h": 8, "gap": 2 }
```

## LED strips
A `row` (or a `column` for a vertical strip) with `first` and `count`.
- The pitch, the distance from one LED to the next, is 1000 mm divided by the LEDs per meter: 30/m is 33.33 mm, 60/m 16.67 mm, 144/m 6.94 mm.
- `gap` is the pitch minus the width of a LED.
- `x` and `y` of the row are the top left corner of the first LED: a 5 mm LED centered 8.33 mm from the start is at x = 5.83.
- A strip around a monitor or desk is several groups, one per side, continuing the numbers: the second side starts with the `first` after the last LED of the first side.
- Rows and columns always go left to right and top to bottom. For LEDs numbered the other way list them in `leds` in that order, from left to right.

```jsonc
{ "row": { "x": 0, "y": 0 }, "first": "LedStripe1", "count": 20, "w": 5, "h": 5, "gap": 11.67 },
{ "column": { "x": 316.73, "y": 16.67 }, "first": "LedStripe21", "count": 10, "w": 5, "h": 5, "gap": 11.67 },
{ "row": { "x": 150.03, "y": 183.37 }, "leds": [ "LedStripe40", "LedStripe39", "LedStripe38", "LedStripe37", "LedStripe36", "LedStripe35", "LedStripe34", "LedStripe33", "LedStripe32", "LedStripe31" ], "w": 5, "h": 5, "gap": 11.67 }
```

## Fans, coolers and pumps
A `ring` per circle of LEDs, centered in the device.
- A 120 mm fan has its outer LEDs at a radius of about 50 mm, a 140 mm fan at about 60 mm. LEDs around the hub are a second ring with a radius of about 20 mm.
- `start` is the angle of the first LED (0 at the top, 90 at the right), `direction` the way the numbers go, seen from the front.
  Both depend on the fan, ask or let the user check them with an effect.
- A logo or a pump head is a single LED or another ring. The LEDs of a ring are centered on their points, a single LED is placed by its top left corner:
  a 30 mm logo in the center of a 120 mm fan is at x = y = 45.

```jsonc
{ "ring": { "x": 60, "y": 60, "radius": 50 }, "first": "Fan1", "count": 12, "w": 8, "h": 8, "shape": "Circle" },
{ "ring": { "x": 60, "y": 60, "radius": 20, "start": 45, "direction": "Counterclockwise" }, "first": "Fan13", "count": 4, "w": 6, "h": 6, "shape": "Circle" },
{ "id": "Fan17", "x": 45, "y": 45, "w": 30, "h": 30, "shape": "Circle" }
```

## Matrices and panels
A `grid` with the number of `columns` and `rows` and the `pitch`. Panels wired back and forth use the `order` `SnakeRows` or `SnakeColumns`.

```jsonc
{ "grid": { "x": 0, "y": 0, "columns": 16, "rows": 16, "pitch": 10, "order": "SnakeRows" }, "first": "LedMatrix1", "w": 10, "h": 10 }
```

## Mainboards, graphics cards and memory
Zones of mainboards and graphics cards are single LEDs where they light up on the board, measured from a photo or the size of the board (ATX is 305 × 244 mm).
Memory modules are a `row` or `column` of LEDs along the light bar.

## Mousepads and headsets
Mousepads with a light edge are groups along the sides, like a strip. Headsets are usually a few zones, like the left and right ear cup.

## Combined devices
A device with LEDs of several kinds, like a keyboard with a wrist rest, lists all types: `"type": [ "Keyboard", "LedStripe" ]`. The ids are the ones the provider reports.
