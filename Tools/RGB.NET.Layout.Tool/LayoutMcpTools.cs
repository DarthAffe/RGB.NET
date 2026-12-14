using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using RGB.NET.Core;
using RGB.NET.Layout.Authoring;

namespace RGB.NET.Layout.Tool;

/// <summary>
/// Defines the tools of the MCP server, the commands of the tool for AI agents.
/// </summary>
/// <remarks>
/// Layouts are given as a file or as text, so agents without access to files can use the tools as well.
/// Relative paths are relative to the directory the server was started in.
/// Wrong input is reported by an <see cref="McpException"/>, the client gets its message as the result of the tool, after "An error occurred invoking 'name': ".
/// </remarks>
internal static class LayoutMcpTools
{
    #region Constants

    // The name of layouts given as text in the problems, like "text(3,5): warning: …"
    private const string TEXT_SOURCE = "text";

    private const string FROM_XML = "xml";
    private const string FROM_KLE = "kle";

    private const string FILE = "The path of the layout file, absolute or relative to the directory the server was started in. Either file or text.";
    private const string TEXT = "The content of the layout file, if it is not a file. Problems name it 'text'. Either file or text.";
    private const string VARIANT = "Applies the variant for a physical keyboard layout: ANSI, ISO, JIS, ABNT or KS. The LEDs of the layout itself if not set.";
    private const string FORCE = "Overwrites existing files.";

    #endregion

    #region Tools

    [McpServerTool(Name = "check", Title = "Check a layout", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Checks a layout and its variants for errors and likely mistakes like overlapping LEDs, unknown LED ids, LEDs outside of the device or missing images. "
               + "Lists the problems with line and position like 'Model.json(12,7): warning: …'. Check after every change, errors keep the layout from loading.")]
    public static string Check([Description(FILE)] string? file = null,
                               [Description(TEXT)] string? text = null)
    {
        LayoutCheckResult result = CheckLayout(file, text);

        StringBuilder builder = new();
        foreach (LayoutProblem problem in result.Problems)
            builder.AppendLine(problem.ToString());

        int errors = result.Problems.Count(x => x.Severity == LayoutProblemSeverity.Error);
        builder.Append($"{LayoutCommands.Count(errors, "error")}, {LayoutCommands.Count(result.Problems.Length - errors, "warning")}.");
        if (result.Layout != null)
            builder.Append($" The layout has {LayoutCommands.Count(result.Layout.Leds.Length, "LED")}"
                         + (result.Layout.Variants.IsEmpty ? "." : $" and the variants {string.Join(", ", result.Layout.Variants.Keys.Order())}."));

        return builder.ToString();
    }

    [McpServerTool(Name = "inspect", Title = "List the LEDs of a layout", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Lists the LEDs of a layout with their resolved position, size and shape in mm as tab-separated values: id, x, y, w, h and shape. "
               + "Notes like the USB ids of the layout are written before the table. Use it to compare numbers instead of adding up positions and widths.")]
    public static string Inspect([Description(FILE)] string? file = null,
                                 [Description(TEXT)] string? text = null,
                                 [Description(VARIANT)] string? variant = null)
    {
        KeyboardLayoutType type = ParseVariant(variant);
        DeviceLayout layout = LoadLayout(CheckLayout(file, text));

        StringBuilder builder = new();
        if (!HasVariant(layout, type))
            builder.Append($"The layout has no variant for {type}, the LEDs of the layout are listed.\n");

        string? usbIds = LayoutInspector.DescribeUsbIds(layout);
        if (usbIds != null)
            builder.Append(usbIds).Append('\n');

        return builder.Append(LayoutInspector.ToTable(layout.GetVariant(type))).ToString();
    }

    [McpServerTool(Name = "render", Title = "Draw a layout", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Draws a layout as a PNG image to look at: the device, its image, the LEDs by shape and their ids. LEDs with problems are red, the problems are listed like by check. "
               + "Look at it after changes and compare it with the device or a photo: are the LEDs where they are on the device, is something overlapping, missing or the wrong size?")]
    public static CallToolResult Render([Description(FILE)] string? file = null,
                                        [Description(TEXT + " Images of the layout are only drawn for files.")] string? text = null,
                                        [Description(VARIANT)] string? variant = null,
                                        [Description("The pixels per mm. Chosen from the size of the layout if not set, about 2000 px for the longer side.")] float? scale = null,
                                        [Description("Draws the ids of the LEDs.")] bool labels = true,
                                        [Description("Draws the images of the device and the LEDs.")] bool images = true,
                                        [Description("The path of an image drawn as the image of the device, like a photo taken from above to compare the LEDs with. It is stretched to the size of the device.")] string? image = null)
    {
        KeyboardLayoutType type = ParseVariant(variant);
        if (scale is <= 0 or float.NaN or float.PositiveInfinity) throw new McpException("The scale has to be a number larger than 0.");

        image = Normalize(image);
        if ((image != null) && !File.Exists(image)) throw new McpException($"{image}: error: The image does not exist.");

        LayoutCheckResult checkResult = CheckLayout(file, text);
        DeviceLayout layout = LoadLayout(checkResult);

        StringBuilder builder = new();
        foreach (LayoutProblem problem in checkResult.Problems)
            builder.AppendLine(problem.ToString());

        if (!HasVariant(layout, type))
        {
            builder.AppendLine($"The layout has no variant for {type}, the LEDs of the layout are drawn.");
            type = KeyboardLayoutType.Unknown;
        }

        file = Normalize(file);
        DeviceLayout applied = layout.GetVariant(type);
        IReadOnlySet<string> marked = LayoutDrawing.GetMarkedLeds(layout, type, checkResult.Problems);
        LayoutRenderOptions options = new()
        {
            Scale = scale,
            Labels = labels,
            ImageDirectory = images && (file != null) ? Path.GetDirectoryName(Path.GetFullPath(file)) : null,
            DeviceImage = image == null ? null : Path.GetFullPath(image),
            MarkedLeds = marked
        };

        using MemoryStream stream = new();
        LayoutRenderResult rendered;
        try
        {
            rendered = LayoutRenderer.Render(applied, stream, LayoutImageFormat.Png, options);
        }
        catch (ArgumentException ex)
        {
            throw new McpException(ex.Message);
        }

        foreach (string unreadable in rendered.UnreadableImages)
            builder.AppendLine($"warning: The image '{unreadable}' cannot be read, only PNG, JPEG, WebP, GIF and BMP are drawn.");

        int markedCount = applied.Leds.Count(x => marked.Contains(x.Id));
        builder.Append($"Rendered {LayoutCommands.Count(applied.Leds.Length, "LED")}, {rendered.Width} x {rendered.Height} px at {rendered.Scale:0.##} px per mm.");
        if (markedCount > 0)
            builder.Append($" {LayoutCommands.Count(markedCount, "LED")} with problems {(markedCount == 1 ? "is" : "are")} red.");

        return new CallToolResult
        {
            Content = [ImageContentBlock.FromBytes(stream.ToArray(), "image/png"), new TextContentBlock { Text = builder.ToString() }]
        };
    }

    [McpServerTool(Name = "ids", Title = "List LED ids", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Lists the LED ids a layout can use, like Keyboard_Escape or Mouse1. The ids are given by the RGB.NET device provider, not by the layout. "
               + "Numbered ids are listed as ranges like LedStripe1..LedStripe2048.")]
    public static string Ids([Description("Lists only ids containing this text, like 'mouse' or 'keyboard_num'. The case is ignored.")] string? filter = null,
                             [Description("Lists numbered ids one by one instead of as ranges.")] bool all = false)
    {
        filter = Normalize(filter);
        List<string> ids = [.. LedIdCatalog.List(filter, all)];
        return ids.Count == 0 ? $"No LED id contains '{filter}'." : string.Join('\n', ids);
    }

    [McpServerTool(Name = "new", Title = "Create a layout from a preset", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Creates a layout from a preset like a keyboard, mouse or LED strip. Without a preset the presets are listed. "
               + "Returns the layout, or writes it to output. The comments in it describe how to fit it to the device.")]
    public static string New([Description("The preset, like keyboard, keyboard-tkl, mouse or strip. The presets are listed if not set.")] string? preset = null,
                             [Description("The vendor of the device.")] string? vendor = null,
                             [Description("The model of the device, it is the file name of the layout.")] string? model = null,
                             [Description("The file or directory to write the layout to. The layout is returned if not set.")] string? output = null,
                             [Description(FORCE)] bool force = false)
    {
        preset = Normalize(preset);
        model = Normalize(model);
        output = Normalize(output);

        if (preset == null)
        {
            int width = LayoutPresets.All.Max(x => x.Name.Length);
            return string.Join('\n', LayoutPresets.All.Select(x => $"{x.Name.PadRight(width)}  {x.Description}"));
        }

        if (!LayoutPresets.TryGet(preset, out LayoutPreset? layoutPreset))
            throw new McpException($"'{preset}' is not a preset. The presets are: {string.Join(", ", LayoutPresets.All.Select(x => x.Name))}.");

        string text = layoutPreset.Create(Normalize(vendor), model);
        if (output == null) return text;

        string fileName = LayoutFiles.GetFileName(model ?? layoutPreset.Name);
        string path = Directory.Exists(output) ? Path.Combine(output, fileName) : output;
        Write(path, force, x => File.WriteAllText(x, text));
        return $"Created {path} from the preset {layoutPreset.Name}. Fit it to the device as its comments describe, then look at it with check and render.";
    }

    [McpServerTool(Name = "convert", Title = "Convert a layout", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Converts layouts of the deprecated XML format or keyboards from keyboard-layout-editor.com (KLE) to JSON. Returns the layouts, or writes them to output. "
               + "XML: Images in the custom data become images of the layout and files for different physical layouts like \"K95-ANSI.xml\" and \"K95-ISO.xml\" "
               + "are merged into one layout with variants. KLE: The downloaded JSON or the raw data, legends become LED ids, a legend can be a LED id as well.")]
    public static string Convert([Description("The format: xml for the deprecated XML layouts or kle for keyboard-layout-editor.com.")] string from = FROM_XML,
                                 [Description("The paths of the files to convert, absolute or relative to the directory the server was started in. Either files or text.")] string[]? files = null,
                                 [Description("The content of a file to convert, if it is not a file. Either files or text.")] string? text = null,
                                 [Description("The directory to write the JSON layouts to. The layouts are returned if not set.")] string? output = null,
                                 [Description(FORCE)] bool force = false,
                                 [Description("KLE only: the vendor of the keyboard.")] string? vendor = null,
                                 [Description("KLE only: the model of the keyboard, it is the file name of the layout.")] string? model = null,
                                 [Description("KLE only: LED ids for legends that are not known, like { \"Fn\": \"Keyboard_Function\" }.")] Dictionary<string, string>? map = null)
    {
        from = Normalize(from)?.ToLowerInvariant() ?? FROM_XML;
        text = Normalize(text);
        output = Normalize(output);
        files = files?.Select(Normalize).OfType<string>().ToArray() is { Length: > 0 } paths ? paths : null;
        if ((files == null) == (text == null)) throw new McpException("Give either files or text to convert.");

        foreach (string file in files ?? [])
            if (!File.Exists(file))
                throw new McpException($"{file}: error: The file does not exist.");

        if ((output != null) && File.Exists(output)) throw new McpException($"{output}: error: The output has to be a directory, it is a file.");

        return from switch
        {
            FROM_XML when (vendor != null) || (model != null) || (map != null) => throw new McpException("vendor, model and map are only used with from kle."),
            FROM_XML => ConvertXml(files, text, output, force),
            FROM_KLE => ConvertKle(files, text, output, force, Normalize(vendor), Normalize(model), map),
            _ => throw new McpException($"'{from}' is not a format to convert from, it is either {FROM_XML} or {FROM_KLE}.")
        };
    }

    [McpServerTool(Name = "guide", Title = "Read the layout guide", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Returns the guide for creating layouts. Read 'skill' first, it is the workflow and the rules, then 'format' and the reference for the device: 'keyboards' or 'devices'.")]
    public static string Guide([Description("The topic: skill, format, keyboards or devices.")] string topic = "skill")
    {
        topic = Normalize(topic) ?? LayoutGuide.Topics[0];
        return LayoutGuide.TryGetTopic(topic, out string? text)
                   ? text
                   : throw new McpException($"'{topic}' is not a topic. The topics are: {string.Join(", ", LayoutGuide.Topics)}.");
    }

    #endregion

    #region Methods

    private static string ConvertXml(string[]? files, string? text, string? output, bool force)
    {
        StringBuilder builder = new();
        List<LegacyLayoutFile> layouts = [];
        if (text != null)
        {
            DeviceLayout layout = Load(Encoding.UTF8.GetBytes(text), out bool isXml);
            if (!isXml) throw new McpException("The layout is already in the JSON format.");

            layouts.Add(new LegacyLayoutFile(string.IsNullOrWhiteSpace(layout.Model) ? "Layout" : layout.Model, layout));
        }
        else
        {
            // Only files of the same directory are merged by the CLI, here they are given together on purpose
            foreach (string file in files!)
            {
                if (!LayoutFiles.TryLoad(file, out DeviceLayout? layout, out LayoutError? error, out bool isXml))
                    builder.AppendLine(new LayoutProblem(LayoutProblemSeverity.Error, error.Message, error.Source, error.Line, error.Position).ToString());
                else if (!isXml)
                    builder.AppendLine($"{file}: error: The layout is already in the JSON format.");
                else
                    layouts.Add(new LegacyLayoutFile(Path.GetFileNameWithoutExtension(file), layout));
            }
        }

        if (layouts.Count == 0) throw new McpException(builder.ToString().TrimEnd());

        foreach (ConvertedLayout converted in LegacyLayoutConverter.Convert(layouts))
        {
            string sources = text == null ? string.Join(", ", converted.Sources.Select(x => x + ".xml")) : TEXT_SOURCE;
            string fileName = LayoutFiles.GetFileName(converted.Name);
            AppendLayout(builder, converted.Layout, sources, fileName, output, force);
            foreach (string note in converted.Notes)
                builder.AppendLine($"  {note}");
        }

        return builder.ToString().TrimEnd();
    }

    private static string ConvertKle(string[]? files, string? text, string? output, bool force, string? vendor, string? model, Dictionary<string, string>? map)
    {
        KleImportOptions options = new() { Vendor = vendor, Model = model, Map = map ?? (IReadOnlyDictionary<string, string>)ImmutableDictionary<string, string>.Empty };

        List<(string Source, string Name, string Text)> inputs = [];
        if (text != null)
            inputs.Add((TEXT_SOURCE, model ?? "Keyboard", text));
        else
            foreach (string file in files!)
                inputs.Add((file, model ?? Path.GetFileNameWithoutExtension(file), ReadText(file)));

        StringBuilder builder = new();
        int converted = 0;
        foreach ((string source, string name, string content) in inputs)
        {
            KleImportResult result = KleImporter.Import(content, source, options);
            foreach (LayoutProblem problem in result.Problems)
                builder.AppendLine(problem.ToString());

            if (result.Layout == null) continue;

            // The downloaded JSON of KLE is a .json as well
            string fileName = LayoutFiles.GetFileName(name);
            if ((output != null) && (source != TEXT_SOURCE) && string.Equals(Path.GetFullPath(Path.Combine(output, fileName)), Path.GetFullPath(source), StringComparison.OrdinalIgnoreCase))
                throw new McpException($"{Path.Combine(output, fileName)}: error: The layout would overwrite the KLE file. Use another output or model.");

            AppendLayout(builder, result.Layout, source, fileName, output, force);
            converted++;
        }

        if (converted == 0) throw new McpException(builder.ToString().TrimEnd());

        return builder.ToString().TrimEnd();
    }

    // Written to the output directory or added as text
    private static void AppendLayout(StringBuilder builder, DeviceLayout layout, string sources, string fileName, string? output, bool force)
    {
        string text = ToText(layout);
        if (output == null)
        {
            builder.AppendLine($"{sources} -> {fileName}:");
            builder.AppendLine(text.TrimEnd());
        }
        else
        {
            string path = Path.Combine(output, fileName);
            Write(path, force, x => File.WriteAllText(x, text));
            builder.AppendLine($"{sources} -> {path}");
        }
    }

    private static LayoutCheckResult CheckLayout(string? file, string? text)
    {
        file = Normalize(file);
        text = Normalize(text);
        if ((file == null) == (text == null)) throw new McpException("Give the layout either as file or as text.");

        if (text != null) return LayoutChecker.Check(Encoding.UTF8.GetBytes(text), TEXT_SOURCE);

        if (!File.Exists(file)) throw new McpException($"{file}: error: The file does not exist.");
        return LayoutChecker.Check(file!);
    }

    // A layout that cannot be loaded is a failed call, the errors are the message
    private static DeviceLayout LoadLayout(LayoutCheckResult result)
        => result.Layout ?? throw new McpException(string.Join('\n', result.Problems.Select(x => x.ToString())));

    private static DeviceLayout Load(byte[] content, out bool isXml)
    {
        try
        {
            return LayoutFiles.Load(content, TEXT_SOURCE, out isXml);
        }
        catch (LayoutException ex)
        {
            LayoutError error = ex.Error;
            throw new McpException(new LayoutProblem(LayoutProblemSeverity.Error, error.Message, error.Source, error.Line, error.Position).ToString());
        }
    }

    private static string ToText(DeviceLayout layout)
    {
        using MemoryStream stream = new();
        DeviceLayoutSerializer.Save(layout, stream);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static string ReadText(string path)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new McpException($"{path}: error: {ex.Message}");
        }
    }

    private static void Write(string path, bool force, Action<string> write)
    {
        if (!force && File.Exists(path)) throw new McpException($"{path}: error: The file exists already. Use force to overwrite it.");

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            write(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException or UnauthorizedAccessException)
        {
            throw new McpException($"{path}: error: {ex.Message}");
        }
    }

    private static KeyboardLayoutType ParseVariant(string? variant)
    {
        variant = Normalize(variant);
        if (variant == null) return KeyboardLayoutType.Unknown;

        return LayoutCommands.TryParseLayoutType(variant, out KeyboardLayoutType type)
                   ? type
                   : throw new McpException($"'{variant}' is not a keyboard layout. Valid layouts are: {LayoutCommands.KEYBOARD_LAYOUTS}.");
    }

    private static bool HasVariant(DeviceLayout layout, KeyboardLayoutType type) => (type == KeyboardLayoutType.Unknown) || layout.Variants.ContainsKey(type);

    // Agents tend to send empty strings for parameters they don't use. Not trimmed, the lines of a layout would shift.
    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    #endregion
}
