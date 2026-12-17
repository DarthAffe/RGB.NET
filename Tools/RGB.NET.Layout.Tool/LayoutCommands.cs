using System;
using System.Collections.Generic;
using System.CommandLine;
using System.CommandLine.Parsing;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text.Json;
using RGB.NET.Core;
using RGB.NET.Layout.Authoring;

namespace RGB.NET.Layout.Tool;

/// <summary>
/// Defines the commands of the rgbnet-layout tool.
/// </summary>
internal static class LayoutCommands
{
    #region Constants

    private static readonly string[] LAYOUT_PATTERNS = ["*.json", "*.xml"];
    private static readonly string[] XML_PATTERNS = ["*.xml"];
    private static readonly string[] KLE_PATTERNS = ["*.json", "*.txt"];

    private const string FROM_XML = "xml";
    private const string FROM_KLE = "kle";

    internal static readonly string KEYBOARD_LAYOUTS = string.Join(", ", Enum.GetNames<KeyboardLayoutType>().Where(x => x != nameof(KeyboardLayoutType.Unknown)));

    #endregion

    #region Methods

    /// <summary>
    /// Creates the root command with all commands of the tool.
    /// </summary>
    /// <returns>The root command.</returns>
    public static RootCommand Create()
    {
        RootCommand root = new("Creates, checks, converts, inspects and renders RGB.NET device layouts. 'guide' explains how, 'skill' writes it as a skill for AI agents.");
        root.Subcommands.Add(CreateNew());
        root.Subcommands.Add(CreateCheck());
        root.Subcommands.Add(CreateInspect());
        root.Subcommands.Add(CreateRender());
        root.Subcommands.Add(CreateIds());
        root.Subcommands.Add(CreateSchema());
        root.Subcommands.Add(CreateConvert());
        root.Subcommands.Add(CreateGuide());
        root.Subcommands.Add(CreateSkill());
        root.Subcommands.Add(CreateMcp());
        return root;
    }

    #region New

    private static Command CreateNew()
    {
        Argument<string?> preset = new("preset")
        {
            Description = $"The preset: {string.Join(", ", LayoutPresets.All.Select(x => x.Name))}. The presets are listed if not set.",
            Arity = ArgumentArity.ZeroOrOne
        };
        Option<string?> output = new("--output", "-o") { Description = "The file or directory to write the layout to. The model or preset as .json in the current directory if not set." };
        Option<string?> vendor = new("--vendor") { Description = "The vendor of the device." };
        Option<string?> model = new("--model") { Description = "The model of the device, it is the file name of the layout." };
        Option<bool> force = new("--force") { Description = "Overwrites an existing layout." };

        Command command = new("new", "Creates a layout from a preset like a keyboard, mouse or LED strip. The comments in the layout describe how to fit it to the device.")
        {
            preset, output, vendor, model, force
        };
        command.SetAction(result => New(result.GetValue(preset), result.GetValue(output), result.GetValue(vendor), result.GetValue(model), result.GetValue(force),
                                        result.InvocationConfiguration.Output, result.InvocationConfiguration.Error));
        return command;
    }

    private static int New(string? name, string? outputPath, string? vendor, string? model, bool force, TextWriter output, TextWriter error)
    {
        if (name == null)
        {
            int width = LayoutPresets.All.Max(x => x.Name.Length);
            foreach (LayoutPreset item in LayoutPresets.All)
                output.WriteLine($"{item.Name.PadRight(width)}  {item.Description}");

            return 0;
        }

        if (!LayoutPresets.TryGet(name, out LayoutPreset? preset))
        {
            error.WriteLine($"'{name}' is not a preset. The presets are: {string.Join(", ", LayoutPresets.All.Select(x => x.Name))}.");
            return 1;
        }

        string fileName = LayoutFiles.GetFileName(string.IsNullOrWhiteSpace(model) ? preset.Name : model);
        string path = outputPath == null ? fileName : Directory.Exists(outputPath) ? Path.Combine(outputPath, fileName) : outputPath;
        if (!Write(path, force, x => File.WriteAllText(x, preset.Create(vendor, model)), error)) return 1;

        output.WriteLine($"Created {path} from the preset {preset.Name}. Fit it to the device as its comments describe, then look at it with check and render.");
        return 0;
    }

    #endregion

    #region Check

    private static Command CreateCheck()
    {
        Argument<string[]> files = new("files") { Description = "The layout files or directories with layout files to check.", Arity = ArgumentArity.OneOrMore };
        RejectOptions(files, " check checks the layout and all of its variants.");
        Option<bool> json = new("--json") { Description = "Writes the problems as JSON." };

        Command command = new("check", "Checks layouts and their variants for errors and likely mistakes like overlapping LEDs or unknown LED ids. Exits with 1 if there are errors.") { files, json };
        command.SetAction(result => Check(result.GetValue(files)!, result.GetValue(json), result.InvocationConfiguration.Output));
        return command;
    }

    private static int Check(string[] paths, bool json, TextWriter output)
    {
        List<LayoutProblem> problems = [];
        List<string> files = GetFiles(paths, LAYOUT_PATTERNS, problems);
        foreach (string file in files)
            problems.AddRange(LayoutChecker.Check(file).Problems);

        int errors = problems.Count(x => x.Severity == LayoutProblemSeverity.Error);
        if (json)
            output.WriteLine(LayoutProblemJson.Write(problems));
        else
        {
            foreach (LayoutProblem problem in problems)
                output.WriteLine(problem);

            output.WriteLine($"Checked {Count(files.Count, "file")}: {Count(errors, "error")}, {Count(problems.Count - errors, "warning")}.");
        }

        return errors > 0 ? 1 : 0;
    }

    #endregion

    #region Inspect

    private static Command CreateInspect()
    {
        Argument<string> file = new("file") { Description = "The layout file." };
        Option<string?> variant = new("--variant") { Description = $"Applies the variant for a physical keyboard layout: {KEYBOARD_LAYOUTS}." };

        Command command = new("inspect", "Lists the LEDs of a layout with their resolved position, size and shape in mm as tab-separated values. Notes like the USB ids of the layout are written to stderr.") { file, variant };
        command.SetAction(result => Inspect(result.GetValue(file)!, result.GetValue(variant), result.InvocationConfiguration.Output, result.InvocationConfiguration.Error));
        return command;
    }

    private static int Inspect(string path, string? variant, TextWriter output, TextWriter error)
    {
        KeyboardLayoutType type = KeyboardLayoutType.Unknown;
        if ((variant != null) && !TryParseLayoutType(variant, out type))
        {
            error.WriteLine($"'{variant}' is not a keyboard layout. Valid layouts are: {KEYBOARD_LAYOUTS}.");
            return 1;
        }

        if (!DeviceLayoutSerializer.TryLoad(path, out DeviceLayout? layout, out LayoutError? loadError))
        {
            error.WriteLine(ToProblem(loadError));
            return 1;
        }

        if ((type != KeyboardLayoutType.Unknown) && !layout.Variants.ContainsKey(type))
            error.WriteLine($"The layout has no variant for {type}, the LEDs of the layout are listed.");

        string? usbIds = LayoutInspector.DescribeUsbIds(layout);
        if (usbIds != null)
            error.WriteLine(usbIds);

        output.Write(LayoutInspector.ToTable(layout.GetVariant(type)));
        return 0;
    }

    #endregion

    #region Render

    private static Command CreateRender()
    {
        Argument<string> file = new("file") { Description = "The layout file." };
        Option<string?> output = new("--output", "-o") { Description = "The .png or .svg file to write. Next to the layout file as .render.png if not set." };
        Option<string?> variant = new("--variant") { Description = $"Applies the variant for a physical keyboard layout: {KEYBOARD_LAYOUTS}." };
        Option<float?> scale = new("--scale") { Description = "The pixels per mm. Chosen from the size of the layout if not set." };
        Option<bool> noLabels = new("--no-labels") { Description = "Draws the LEDs without their ids." };
        Option<bool> noImages = new("--no-images") { Description = "Draws the device and LEDs without their images." };
        Option<string?> image = new("--image") { Description = "Draws this image as the image of the device, like a photo taken from above to compare the LEDs with. It is stretched to the size of the device." };

        Command command = new("render", "Draws a layout as an image to look at: the device, its image, the LEDs by shape and their ids. "
                                      + "LEDs with problems are red, the problems are listed like by check.")
        {
            file, output, variant, scale, noLabels, noImages, image
        };
        command.SetAction(result => Render(result.GetValue(file)!, result.GetValue(output), result.GetValue(variant), result.GetValue(scale),
                                           !result.GetValue(noLabels), !result.GetValue(noImages), result.GetValue(image),
                                           result.InvocationConfiguration.Output, result.InvocationConfiguration.Error));
        return command;
    }

    private static int Render(string path, string? outputPath, string? variant, float? scale, bool labels, bool images, string? deviceImage, TextWriter output, TextWriter error)
    {
        KeyboardLayoutType type = KeyboardLayoutType.Unknown;
        if ((variant != null) && !TryParseLayoutType(variant, out type))
        {
            error.WriteLine($"'{variant}' is not a keyboard layout. Valid layouts are: {KEYBOARD_LAYOUTS}.");
            return 1;
        }

        if (scale is <= 0 or float.NaN or float.PositiveInfinity)
        {
            error.WriteLine("The scale has to be a number larger than 0.");
            return 1;
        }

        outputPath ??= Path.ChangeExtension(path, null) + (type == KeyboardLayoutType.Unknown ? ".render.png" : $"-{type}.render.png");
        LayoutImageFormat? format = Path.GetExtension(outputPath).ToLowerInvariant() switch
        {
            ".png" => LayoutImageFormat.Png,
            ".svg" => LayoutImageFormat.Svg,
            _ => null
        };

        if (format == null)
        {
            error.WriteLine($"{outputPath}: error: The output has to be a .png or .svg file.");
            return 1;
        }

        if (!File.Exists(path))
        {
            error.WriteLine($"{path}: error: The file does not exist.");
            return 1;
        }

        if ((deviceImage != null) && !File.Exists(deviceImage))
        {
            error.WriteLine($"{deviceImage}: error: The image does not exist.");
            return 1;
        }

        LayoutCheckResult checkResult = LayoutChecker.Check(path);
        foreach (LayoutProblem problem in checkResult.Problems)
            (checkResult.Layout == null ? error : output).WriteLine(problem);

        if (checkResult.Layout is not { } layout) return 1;

        // An image the layout uses is never replaced by its rendering
        if (IsImageOf(layout, path, deviceImage, outputPath))
        {
            error.WriteLine($"{outputPath}: error: The layout uses this file as an image. Choose another output with -o.");
            return 1;
        }

        if ((type != KeyboardLayoutType.Unknown) && !layout.Variants.ContainsKey(type))
        {
            error.WriteLine($"The layout has no variant for {type}, the LEDs of the layout are drawn.");
            type = KeyboardLayoutType.Unknown;
        }

        DeviceLayout applied = layout.GetVariant(type);
        IReadOnlySet<string> marked = LayoutDrawing.GetMarkedLeds(layout, type, checkResult.Problems);
        LayoutRenderOptions options = new()
        {
            Scale = scale,
            Labels = labels,
            ImageDirectory = images ? Path.GetDirectoryName(Path.GetFullPath(path)) : null,
            DeviceImage = deviceImage == null ? null : Path.GetFullPath(deviceImage),
            MarkedLeds = marked
        };

        LayoutRenderResult rendered;
        try
        {
            // Rendered first, so a failed render leaves no broken file
            using MemoryStream stream = new();
            rendered = LayoutRenderer.Render(applied, stream, format.Value, options);
            File.WriteAllBytes(outputPath, stream.ToArray());
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            error.WriteLine($"{outputPath}: error: {ex.Message}");
            return 1;
        }

        foreach (string image in rendered.UnreadableImages)
            output.WriteLine($"{path}: warning: The image '{image}' cannot be read, only PNG, JPEG, WebP, GIF and BMP are drawn.");

        int markedCount = applied.Leds.Count(x => marked.Contains(x.Id));
        output.WriteLine($"Rendered {Count(applied.Leds.Length, "LED")} to {outputPath}, {rendered.Width} x {rendered.Height} px at {rendered.Scale:0.##} px per mm."
                       + (markedCount > 0 ? $" {Count(markedCount, "LED")} with problems {(markedCount == 1 ? "is" : "are")} red." : string.Empty));
        return 0;
    }

    private static bool IsImageOf(DeviceLayout layout, string path, string? deviceImage, string outputPath)
    {
        StringComparer comparer = OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
        string output = Path.GetFullPath(outputPath);
        if ((deviceImage != null) && comparer.Equals(Path.GetFullPath(deviceImage), output)) return true;

        string directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        IEnumerable<string> images = [.. Images(layout.Image, layout.Images),
                                      .. layout.Variants.Values.SelectMany(x => Images(x.Image, x.Images)),
                                      .. layout.Leds.Concat(layout.Variants.Values.SelectMany(x => x.Leds)).SelectMany(x => Images(x.Image, x.Images))];
        return images.Any(x => comparer.Equals(Path.GetFullPath(Path.Combine(directory, x)), output));

        static IEnumerable<string> Images(string? image, ImmutableDictionary<string, string> images)
            => image == null ? images.Values : images.Values.Prepend(image);
    }

    #endregion

    #region Ids

    private static Command CreateIds()
    {
        Argument<string?> filter = new("filter") { Description = "Lists only ids containing this text, the case is ignored.", Arity = ArgumentArity.ZeroOrOne };
        Option<bool> all = new("--all") { Description = "Lists numbered ids one by one instead of as ranges like LedStripe1..LedStripe2048." };

        Command command = new("ids", "Lists the LED ids a layout can use.") { filter, all };
        command.SetAction(result =>
        {
            TextWriter output = result.InvocationConfiguration.Output;
            foreach (string name in LedIdCatalog.List(result.GetValue(filter), result.GetValue(all)))
                output.WriteLine(name);
        });
        return command;
    }

    #endregion

    #region Schema

    private static Command CreateSchema()
    {
        Option<string?> file = new("--output", "-o") { Description = "The file to write the schema to instead of the output." };
        Option<bool> force = new("--force") { Description = "Overwrites an existing file." };

        Command command = new("schema", "Writes the JSON schema of the layout format.") { file, force };
        command.SetAction(result =>
        {
            string? path = result.GetValue(file);
            if (path == null)
            {
                result.InvocationConfiguration.Output.Write(LayoutSchema.Text);
                return 0;
            }

            return Write(path, result.GetValue(force), x => File.WriteAllText(x, LayoutSchema.Text), result.InvocationConfiguration.Error) ? 0 : 1;
        });
        return command;
    }

    #endregion

    #region Guide

    private static Command CreateGuide()
    {
        Argument<string?> topic = new("topic")
        {
            Description = $"The topic: {string.Join(", ", LayoutGuide.Topics)}. The workflow ({LayoutGuide.Topics[0]}) if not set.",
            Arity = ArgumentArity.ZeroOrOne
        };

        Command command = new("guide", "Writes the guide for creating layouts: the workflow, the format, keyboards and other devices. The same text as the skill.") { topic };
        command.SetAction(result =>
        {
            string name = result.GetValue(topic) ?? LayoutGuide.Topics[0];
            if (!LayoutGuide.TryGetTopic(name, out string? text))
            {
                result.InvocationConfiguration.Error.WriteLine($"'{name}' is not a topic. The topics are: {string.Join(", ", LayoutGuide.Topics)}.");
                return 1;
            }

            result.InvocationConfiguration.Output.Write(text);
            return 0;
        });
        return command;
    }

    #endregion

    #region Skill

    private static Command CreateSkill()
    {
        Argument<string> directory = new("directory")
        {
            Description = $"The directory to write the skill to, it is written to a folder '{LayoutGuide.SKILL_NAME}' in it. For Claude Code that is .claude/skills of a project or of the user."
        };
        Option<bool> force = new("--force") { Description = "Overwrites an existing skill." };

        Command command = new("skill", "Writes the guide as an agent skill for AI agents, so they can create layouts with this tool.") { directory, force };
        command.SetAction(result => Skill(result.GetValue(directory)!, result.GetValue(force), result.InvocationConfiguration.Output, result.InvocationConfiguration.Error));
        return command;
    }

    private static int Skill(string directory, bool force, TextWriter output, TextWriter error)
    {
        string root = Path.Combine(directory, LayoutGuide.SKILL_NAME);
        string skill = Path.Combine(root, LayoutGuide.Files[0].Path);
        if (!force && File.Exists(skill))
        {
            error.WriteLine($"{skill}: error: The skill exists already. Use --force to overwrite it.");
            return 1;
        }

        foreach (LayoutGuideFile file in LayoutGuide.Files)
            if (!Write(Path.Combine(root, file.Path), true, x => File.WriteAllText(x, file.Text), error))
                return 1;

        output.WriteLine($"Wrote the skill to {root}: {string.Join(", ", LayoutGuide.Files.Select(x => x.Path))}.");
        return 0;
    }

    #endregion

    #region Mcp

    private static Command CreateMcp()
    {
        Command command = new("mcp", "Runs as an MCP server on stdin and stdout, so AI agents can use check, inspect, render, ids, new, convert and the guide as tools. "
                                   + "It is started by the agent, like with 'claude mcp add rgbnet-layout -- rgbnet-layout mcp' for Claude Code.");
        command.SetAction(async (_, token) =>
        {
            await LayoutMcpServer.RunAsync(token).ConfigureAwait(false);
            return 0;
        });
        return command;
    }

    #endregion

    #region Convert

    private static Command CreateConvert()
    {
        Argument<string[]> files = new("files") { Description = "The files or directories with files to convert.", Arity = ArgumentArity.OneOrMore };
        RejectOptions(files);
        Option<string> from = new("--from") { Description = "The format of the files: the deprecated XML layouts or keyboards from keyboard-layout-editor.com.", DefaultValueFactory = _ => FROM_XML };
        from.AcceptOnlyFromAmong(FROM_XML, FROM_KLE);
        Option<string?> output = new("--output", "-o") { Description = "The directory to write the JSON layouts to. Next to the converted files if not set." };
        Option<bool> force = new("--force") { Description = "Overwrites existing JSON layouts." };
        Option<string?> map = new("--map") { Description = "KLE only: a JSON file with LED ids for legends, like { \"Fn\": \"Keyboard_Function\" }." };
        Option<string?> vendor = new("--vendor") { Description = "KLE only: the vendor of the keyboard." };
        Option<string?> model = new("--model") { Description = "KLE only: the model of the keyboard, it is the file name of the layout." };

        Command command = new("convert", "Converts layouts of the deprecated XML format or keyboards from keyboard-layout-editor.com (KLE) to JSON. "
                                       + "XML: Images in the custom data become images of the layout and files for different physical layouts like \"K95-ANSI.xml\" "
                                       + "and \"K95-ISO.xml\" are merged into one layout with variants. "
                                       + "KLE: The downloaded JSON or the raw data, legends become LED ids, a legend can be a LED id as well.")
        {
            files, from, output, force, map, vendor, model
        };
        command.SetAction(result =>
        {
            TextWriter outputWriter = result.InvocationConfiguration.Output;
            TextWriter error = result.InvocationConfiguration.Error;
            if (result.GetValue(from) == FROM_KLE)
                return ConvertKle(result.GetValue(files)!, result.GetValue(output), result.GetValue(force), result.GetValue(map), result.GetValue(vendor), result.GetValue(model),
                                  outputWriter, error);

            if ((result.GetValue(map) != null) || (result.GetValue(vendor) != null) || (result.GetValue(model) != null))
            {
                error.WriteLine("--map, --vendor and --model are only used with --from kle.");
                return 1;
            }

            return Convert(result.GetValue(files)!, result.GetValue(output), result.GetValue(force), outputWriter, error);
        });
        return command;
    }

    private static int Convert(string[] paths, string? outputDirectory, bool force, TextWriter output, TextWriter error)
    {
        List<LayoutProblem> problems = [];
        List<string> files = GetFiles(paths, XML_PATTERNS, problems);
        int errors = problems.Count;
        foreach (LayoutProblem problem in problems)
            error.WriteLine(problem);

        // Only files of the same directory are merged
        foreach (IGrouping<string, string> directory in files.GroupBy(x => Path.GetDirectoryName(Path.GetFullPath(x)) ?? string.Empty))
        {
            List<LegacyLayoutFile> layouts = [];
            foreach (string file in directory)
            {
                if (!LayoutFiles.TryLoad(file, out DeviceLayout? layout, out LayoutError? loadError, out bool isXml))
                {
                    error.WriteLine(ToProblem(loadError));
                    errors++;
                }
                else if (!isXml)
                {
                    error.WriteLine($"{file}: error: The layout is already in the JSON format.");
                    errors++;
                }
                else
                    layouts.Add(new LegacyLayoutFile(Path.GetFileNameWithoutExtension(file), layout));
            }

            string target = outputDirectory ?? directory.Key;
            foreach (ConvertedLayout converted in LegacyLayoutMerger.Merge(layouts))
                if (!Save(converted, target, force, output, error))
                    errors++;
        }

        return errors > 0 ? 1 : 0;
    }

    private static bool Save(ConvertedLayout converted, string directory, bool force, TextWriter output, TextWriter error)
    {
        string path = Path.Combine(directory, converted.Name + ".json");
        if (!Save(converted.Layout, path, force, error)) return false;

        output.WriteLine($"{string.Join(", ", converted.Sources.Select(x => x + ".xml"))} -> {path}");
        foreach (string note in converted.Notes)
            output.WriteLine($"  {note}");

        return true;
    }

    private static int ConvertKle(string[] paths, string? outputDirectory, bool force, string? mapPath, string? vendor, string? model, TextWriter output, TextWriter error)
    {
        IReadOnlyDictionary<string, string> map = ImmutableDictionary<string, string>.Empty;
        if ((mapPath != null) && !TryReadMap(mapPath, out map, error)) return 1;

        List<LayoutProblem> problems = [];
        List<string> files = GetFiles(paths, KLE_PATTERNS, problems);
        int errors = problems.Count;
        foreach (LayoutProblem problem in problems)
            error.WriteLine(problem);

        KleImportOptions options = new() { Vendor = vendor, Model = model, Map = map };
        foreach (string file in files)
        {
            // The downloaded JSON of KLE is a .json as well
            string fileName = LayoutFiles.GetFileName(string.IsNullOrWhiteSpace(model) ? Path.GetFileNameWithoutExtension(file) : model);
            string path = Path.Combine(outputDirectory ?? Path.GetDirectoryName(Path.GetFullPath(file)) ?? string.Empty, fileName);
            if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(file), StringComparison.OrdinalIgnoreCase))
            {
                error.WriteLine($"{path}: error: The layout would overwrite the KLE file. Use --output or --model.");
                errors++;
                continue;
            }

            string text;
            try
            {
                text = File.ReadAllText(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                error.WriteLine($"{file}: error: {ex.Message}");
                errors++;
                continue;
            }

            KleImportResult result = KleImporter.Import(text, file, options);
            foreach (LayoutProblem problem in result.Problems)
                (problem.Severity == LayoutProblemSeverity.Error ? error : output).WriteLine(problem);

            if (result.Layout == null)
            {
                errors++;
                continue;
            }

            if (!Save(result.Layout, path, force, error))
            {
                errors++;
                continue;
            }

            output.WriteLine($"{file} -> {path}");
        }

        return errors > 0 ? 1 : 0;
    }

    private static bool TryReadMap(string path, out IReadOnlyDictionary<string, string> map, TextWriter error)
    {
        map = ImmutableDictionary<string, string>.Empty;
        try
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if ((document.RootElement.ValueKind == JsonValueKind.Object) && document.RootElement.EnumerateObject().All(x => x.Value.ValueKind == JsonValueKind.String))
            {
                map = document.RootElement.EnumerateObject().ToDictionary(x => x.Name, x => x.Value.GetString()!, StringComparer.Ordinal);
                return true;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error.WriteLine($"{path}: error: {ex.Message}");
            return false;
        }
        catch (JsonException)
        {
            // Reported below
        }

        error.WriteLine($"{path}: error: The map has to be a JSON object with legends and LED ids, like {{ \"Fn\": \"Keyboard_Function\" }}.");
        return false;
    }

    private static bool Save(DeviceLayout layout, string path, bool force, TextWriter error) => Write(path, force, x => DeviceLayoutSerializer.Save(layout, x), error);

    #endregion

    private static bool Write(string path, bool force, Action<string> write, TextWriter error)
    {
        if (!force && File.Exists(path))
        {
            error.WriteLine($"{path}: error: The file exists already. Use --force to overwrite it.");
            return false;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            write(path);
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException or UnauthorizedAccessException)
        {
            error.WriteLine($"{path}: error: {ex.Message}");
            return false;
        }
    }

    // Unknown options would be taken as files by an argument with more values
    private static void RejectOptions(Argument<string[]> argument, string? hint = null)
        => argument.Validators.Add(result =>
        {
            foreach (Token token in result.Tokens)
                if (token.Value.StartsWith('-') && !File.Exists(token.Value) && !Directory.Exists(token.Value))
                    result.AddError($"'{token.Value}' is not an option of this command.{hint}");
        });

    // Directories are searched for the patterns, not recursively
    private static List<string> GetFiles(string[] paths, string[] patterns, List<LayoutProblem> problems)
    {
        List<string> files = [];
        foreach (string path in paths)
        {
            if (Directory.Exists(path))
                files.AddRange(patterns.SelectMany(x => Directory.EnumerateFiles(path, x, new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive, MatchType = MatchType.Simple }))
                                       .Order(StringComparer.Ordinal));
            else if (File.Exists(path))
                files.Add(path);
            else
                problems.Add(new LayoutProblem(LayoutProblemSeverity.Error, "The file does not exist.", path, 0, 0));
        }

        return files;
    }

    private static LayoutProblem ToProblem(LayoutError error) => new(LayoutProblemSeverity.Error, error.Message, error.Source, error.Line, error.Position);

    internal static bool TryParseLayoutType(string text, out KeyboardLayoutType type)
    {
        type = Enum.GetValues<KeyboardLayoutType>().FirstOrDefault(x => (x != KeyboardLayoutType.Unknown) && string.Equals(x.ToString(), text, StringComparison.OrdinalIgnoreCase));
        return type != KeyboardLayoutType.Unknown;
    }

    internal static string Count(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";

    #endregion
}
