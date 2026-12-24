[RGB.NET](https://github.com/DarthAffe/RGB.NET) Layout-Tool.

`rgbnet-layout` creates, checks, converts, inspects and renders RGB.NET device layouts.

## Installation
```
dotnet tool install -g RGB.NET.Layout.Tool
```
`render` runs on Windows (x64, x86, ARM64), macOS (x64, ARM64) and Linux (x64, ARM64, ARM32, also with musl like Alpine). The other commands need only .NET.

## Commands
- `rgbnet-layout new [preset] [--model K1] [--vendor Name] [-o file] [--force]` creates a layout from a preset: `keyboard` (full-size), `keyboard-tkl`, `keyboard-60`,
  `mouse`, `strip`, `fan`, `matrix` or `generic`. The keyboards have an ISO variant, comments in the layout describe how to fit it to the device.
  Without a preset the presets are listed.
- `rgbnet-layout check <files> [--json]` checks layouts and their variants for errors and likely mistakes like overlapping LEDs, unknown LED ids or missing images. Exits with 1 if there are errors.
- `rgbnet-layout inspect <file> [--variant ISO]` lists the LEDs with their resolved position, size and shape in mm, and the USB ids of the layout.
- `rgbnet-layout render <file> [-o file.png|file.svg] [--variant ISO] [--scale 4] [--no-labels] [--no-images] [--image photo.png]` draws the layout as an image to look at:
  the device, its image, the LEDs by shape and their ids. LEDs with problems are red and the problems are listed like by `check`.
  `--image` draws a photo of the device from above instead of its image, to compare the LEDs with it.
- `rgbnet-layout ids [filter] [--all]` lists the LED ids a layout can use.
- `rgbnet-layout schema [-o file] [--force]` writes the JSON schema of the layout format.
- `rgbnet-layout convert <files> [-o directory] [--force]` converts layouts of the deprecated XML format to JSON.
  Images in the custom data become images of the layout and files like `K95-ANSI.xml` and `K95-ISO.xml` are merged into one layout with variants.
  With `-o` the paths of the images are changed to be relative to the new directory. A file that can't be converted doesn't stop the others, and `--force` never overwrites a layout written by the same command.
- `rgbnet-layout convert --from kle <files> [--model K1] [--vendor Name] [--map legends.json] [-o directory] [--force]` converts keyboards from
  [keyboard-layout-editor.com](http://www.keyboard-layout-editor.com), the downloaded JSON or the raw data. The legends become LED ids, like `Esc` is `Keyboard_Escape`,
  a legend can be a LED id as well. Unknown legends become `Keyboard_Custom` LEDs with a warning, `--map` maps them: `{ "Fn": "Keyboard_Function" }`.
  Keys like the ISO enter get a shape, rotated keys are placed unrotated.
- `rgbnet-layout guide [topic]` writes the guide for creating layouts: the workflow, `format`, `keyboards` and `devices`.
- `rgbnet-layout skill <directory> [--force]` writes the guide as an [agent skill](https://agentskills.io) to `<directory>/rgbnet-layout`.
- `rgbnet-layout mcp` runs the tool as an [MCP](https://modelcontextprotocol.io) server on stdin and stdout, see below.

## AI agents
The tool is made to be used by AI agents as well: the output names the file, line and position of problems, `inspect` lists exact numbers and `render` gives them an image to look at.
To teach an agent the format and the workflow, install the skill, for Claude Code in a project with
```
rgbnet-layout skill .claude/skills
```
or print the guide into the conversation with `rgbnet-layout guide`. Output that is redirected, like to an agent, is UTF-8.

### MCP server
Agents that cannot run commands, or should not, can use the tool as an MCP server. It is started by the agent, for Claude Code with
```
claude mcp add rgbnet-layout -- rgbnet-layout mcp
```
and for clients configured by JSON, like Claude Desktop, with
```json
{ "mcpServers": { "rgbnet-layout": { "command": "rgbnet-layout", "args": [ "mcp" ] } } }
```
The tools `check`, `inspect`, `render`, `ids`, `new`, `convert` and `guide` do the same as the commands. They take a layout as a file or as text,
so they work for agents without access to files as well. `convert` merges the files it is given even if they are in different directories. `render` returns the PNG image, `new` and `convert` return the layout or write it if an output is given.
Relative paths are relative to the directory the server was started in. The topics of the guide and the schema are resources as well (`rgbnet-layout://guide/format`, `rgbnet-layout://schema`).

## Third-party
The labels of `render` use [Roboto Condensed](https://github.com/googlefonts/RobotoCondensed), licensed under the [SIL Open Font License 1.1](Fonts/OFL.txt).
