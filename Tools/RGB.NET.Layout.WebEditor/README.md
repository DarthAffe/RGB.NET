[RGB.NET](https://github.com/DarthAffe/RGB.NET) Layout-Editor.

The layout editor creates, edits and checks RGB.NET device layouts in the browser: **https://darthaffe.github.io/RGB.NET/**

It is a static page, nothing is uploaded. Layouts and images stay in the browser until they are downloaded.

## Opening Layouts
- **Open…**, dropping files on the window or **Paste…** (Ctrl+V works as well) open layouts in the JSON format,
  layouts in the deprecated XML format and keyboards from [keyboard-layout-editor.com](http://www.keyboard-layout-editor.com).
- Images dropped or opened together with a layout are shown. They are found by their path and, as browsers only give file names, by their file name.
- XML layouts of one device for different physical layouts, like `Model-ANSI.xml` and `Model-ISO.xml`, become one layout with variants.
- **New…** creates a layout from the presets of the [rgbnet-layout](https://www.nuget.org/packages/RGB.NET.Layout.Tool) tool.
- **Download** saves the layout in the JSON format, named after its model.

## Editing
The view draws the device, its image and the LEDs with their ids. LEDs with problems are red, the problems are the ones `rgbnet-layout check` finds.
A click on a problem selects its LED and shows its line in the source.

| | |
|---|---|
| Click, Shift or Ctrl + click | Select a LED, add it to the selection or remove it |
| Drag on the background | Select the LEDs inside the box |
| Drag a LED | Move the selected LEDs, on the grid chosen in the toolbar (0.25u, 1 mm or off). Alt ignores the grid |
| Drag a handle | Resize the selected LED |
| Arrows, Shift + arrows | Move the selected LEDs by a step of the grid or by a larger one |
| Delete | Delete the selected LEDs, in a variant remove them from it |
| Ctrl+Z, Ctrl+Y, Ctrl+A, Esc | Undo, redo, select everything, select nothing |
| Wheel, middle mouse or Space + drag | Zoom and pan |

The panels show and change the selected LEDs and the device. Lengths are typed in mm, like `12.5`, or in units, like `1.5u`.
**Add…** adds a LED, a row, a column, a grid or a ring.

In a variant like `ISO` a change is made where the LED is defined: a LED of the layout itself changes for every variant without an own one.
**Own LED in ISO** gives the variant its own copy to change.

## Source
**Source** shows the text of the layout, with completion and descriptions from the schema. Typed text is checked when typing pauses and shown in the view.
A change in the view writes the text anew: comments and the formatting are lost then, undo gets them back.

## AI
**AI…** writes a prompt for the AI chat you use: the task, the guide to the format, the layout and its problems.
Paste it into the chat together with a photo or the specs of the device and paste the answer back, the layout in it replaces the shown one and is checked.
The editor talks to no AI itself, there are no keys or accounts.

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
