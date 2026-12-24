[RGB.NET](https://github.com/DarthAffe/RGB.NET) Layout-Editor.

The layout editor creates, edits and checks RGB.NET device layouts in the browser: **https://darthaffe.github.io/RGB.NET/**

It is a static page, nothing is uploaded. Layouts and images stay in the browser until they are downloaded.

## Opening Layouts
- **Open**, dropping files on the window or **Paste** (Ctrl+V works as well) open layouts in the JSON format,
  layouts in the deprecated XML format and keyboards from [keyboard-layout-editor.com](http://www.keyboard-layout-editor.com).
- Images dropped or opened together with a layout are shown. They are found by their path and, as browsers only give file names, by their file name.
- XML layouts of one device for different physical layouts, like `Model-ANSI.xml` and `Model-ISO.xml`, become one layout with variants.
- **New** and the start page create a layout from the presets of the [rgbnet-layout](https://www.nuget.org/packages/RGB.NET.Layout.Tool) tool.
- **Download** saves the layout in the JSON format, named after its model. Layouts marked as unsaved were not downloaded in their current state,
  the editor asks before they are closed.

## Editing
The view draws the device, its image and the LEDs with their ids. LEDs with problems are orange, the problems are the ones `rgbnet-layout check` finds.
They are listed under **Problems** below the view: a click selects the LED, a click on the line shows it in the source.

The tools on the left decide what the mouse does in the view:

| | |
|---|---|
| Select (V) | Click, Shift or Ctrl + click selects a LED, adds it to the selection or removes it. A box dragged on the background selects the LEDs inside it.<br>Dragging moves the selected LEDs on the grid chosen at the bottom of the view (0.25u, 1 mm or off), Alt ignores the grid. The handles resize the selected LED. |
| Pan (H) | Dragging pans the view. The wheel zooms and the middle mouse or Space + drag pan with every tool. |
| Measure (M) | Dragging measures a distance, like between two keys on a photo of the device. |
| LED, row, column, grid, ring | Adds LEDs: the panel on the right asks for their ids, number and size, a click in the view places them. A preview shows where they go. |
| Pen (P) | Draws the shape of a new LED: a click adds a corner, a drag a smooth point. A click on the first point or Enter closes the shape, Backspace takes the last point back. The panel asks for the id. |

| | |
|---|---|
| Arrows, Shift + arrows | Move the selected LEDs by a step of the grid or by a larger one |
| G | Turns the grid off and back on |
| Delete | Delete the selected LEDs, in a variant remove them from it |
| Ctrl+Z, Ctrl+Y, Ctrl+A, Esc | Undo, redo, select everything, select nothing or go back to the select tool |

The panel on the right shows and changes the selected LEDs and the device. Lengths are typed in mm, like `12.5`, or in units, like `1.5u`.

### Shapes
A double-click on a LED, or **Edit shape** in the panel, edits its shape in the view. A rectangle or circle becomes a path. The pen draws new ones.

| | |
|---|---|
| Drag a point | Moves it on the grid, Alt ignores the grid. The shape tools have their own grid, it starts off |
| Drag a handle | Bends the curves at the point. The handles of a smooth point stay on a line, Alt lets them go apart |
| Double-click a line | Adds a point there |
| Delete | Removes the selected point |
| C | Makes the selected point a corner or smooth |
| Arrows | Move the selected point |
| Esc, Enter | Done |

Every change fits the LED to its shape: RGB.NET takes the color of a LED from its box, so the box should not be larger than the shape.

The outline of the device is changed the same way: **Edit outline** in the device panel (Edit) edits its points, **Draw outline** draws it with the pen,
like around the device on a photo. The device starts at 0, 0 and its size is fitted to the outline. An outline that goes further left or up moves 0, 0 there,
the LEDs are moved along so they stay where they are on the device.

**Slice into LEDs** cuts the shape of a LED into LEDs, like a light bar that is one shape made of several LEDs: draw or edit the whole shape, then drag cuts across it.
A cut has to start and end outside of the shape, it cuts every piece it crosses and curves stay curves. The ends of a cut can be dragged, Delete removes the selected cut.
The pieces are numbered along the shape and get ids counted up from the first one, like `Mouse3`, `Mouse4`, … **Number by clicking** numbers them in the order they are clicked,
for devices whose LEDs are not in order, and every id can be typed. **Slice into … LEDs** or Enter replaces the LED by its pieces, each one with its box fitted to it.

In a variant like `ISO` a change is made where the LED is defined: a LED of the layout itself changes for every variant without an own one.
**Own LED in ISO** gives the variant its own copy to change.

## Source
**Source** below the view shows the text of the layout, with completion and descriptions from the schema. Typed text is checked when typing pauses and shown in the view.
A change in the view writes the text anew: comments and the formatting are lost then, undo gets them back.

## AI
**AI assist** writes a prompt for the AI chat you use: the task, the guide to the format, the layout and its problems.
The guide can be left out for a chat that has the rgbnet-layout skill.
Paste it into the chat together with a photo or the specs of the device and paste the answer back. The layout in it is checked and compared with the shown one,
then it replaces the shown one or is opened as a new layout. The editor talks to no AI itself, there are no keys or accounts.

## Development
```
dotnet run --project Tools/RGB.NET.Layout.WebEditor
```
The editor is a Blazor WebAssembly app. Its state lives in plain classes in `Editing/` with tests in `Tests/RGB.NET.Layout.WebEditor.Tests`,
the views are in `Views/` and what needs the browser is in `wwwroot/js/editor.js`.

The workflow [pages.yml](https://github.com/DarthAffe/RGB.NET/blob/master/.github/workflows/pages.yml) publishes it to GitHub Pages for every push to `master`.
Pages has to use "GitHub Actions" as its source.

## Third-party
- [Monaco Editor](https://github.com/microsoft/monaco-editor) (MIT), from the [BlazorMonaco](https://github.com/serdarciplak/BlazorMonaco) package (MIT).
- The labels use [Roboto Condensed](https://github.com/googlefonts/RobotoCondensed), licensed under the [SIL Open Font License 1.1](../RGB.NET.Layout.Tool/Fonts/OFL.txt).
