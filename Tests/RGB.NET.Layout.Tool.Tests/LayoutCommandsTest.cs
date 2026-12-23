using System;
using System.CommandLine;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Layout.Authoring;

namespace RGB.NET.Layout.Tool.Tests;

[TestClass]
public class LayoutCommandsTest
{
    #region Constants

    private const string VALID = """{ "format": 2, "leds": [ { "id": "Keyboard_A", "x": 0, "y": 0 } ], "variants": { "ISO": { "leds": [ { "id": "Keyboard_A", "x": 5, "y": 0 } ] } } }""";
    private const string WARNING = """{ "format": 2, "leds": [ { "id": "Keyboard_Escap", "x": 0, "y": 0 } ] }""";
    private const string INVALID_XML = "<Device><Width>wide</Width></Device>";

    #endregion

    #region Properties & Fields

    private string _root;

    #endregion

    #region Setup

    [TestInitialize]
    public void Initialize()
    {
        _root = Path.Combine(Path.GetTempPath(), $"RGB.NET.Layout.Tool.Tests.{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void Cleanup() => Directory.Delete(_root, true);

    #endregion

    #region Helper

    private static (int Code, string Output, string Error) Run(params string[] args)
    {
        StringWriter output = new();
        StringWriter error = new();
        int code = LayoutCommands.Create().Parse(args).Invoke(new InvocationConfiguration { Output = output, Error = error });

        return (code, output.ToString().ReplaceLineEndings("\n"), error.ToString().ReplaceLineEndings("\n"));
    }

    private string Write(string name, string content)
    {
        string path = Path.Combine(_root, name);
        File.WriteAllText(path, content);
        return path;
    }

    private static string Xml(string model, string leds)
        => $"<Device><Name>{model}</Name><Type>Keyboard</Type><Model>K1</Model><Leds>{leds}</Leds></Device>";

    #endregion

    #region Tests

    [TestMethod]
    public void NewTest()
    {
        (int code, string output, string error) = Run("new");
        Assert.AreEqual((0, ""), (code, error));
        Assert.StartsWith("keyboard      Full-size keyboard with 104 keys (ANSI) and the ISO variant with 105 keys.\n", output);
        Assert.HasCount(LayoutPresets.All.Length, output.Split('\n', StringSplitOptions.RemoveEmptyEntries));

        string path = Path.Combine(_root, "Strip.json");
        Assert.AreEqual((0, $"Created {path} from the preset strip. Fit it to the device as its comments describe, then look at it with check and render.\n", ""),
                        Run("new", "strip", "-o", path));
        Assert.IsTrue(LayoutPresets.TryGet("strip", out LayoutPreset strip));
        Assert.AreEqual(strip.Text, File.ReadAllText(path));

        Assert.AreEqual((1, "", $"{path}: error: The file exists already. Use --force to overwrite it.\n"), Run("new", "fan", "-o", path));
        Assert.AreEqual(0, Run("new", "fan", "-o", path, "--force").Code);
        Assert.AreEqual(RGBDeviceType.Fan, DeviceLayoutSerializer.Load(path).Type);

        // The model is the name of the file in a directory, like the file-system resolver looks for it
        string target = Path.Combine(_root, "K1 - Pro.json");
        Assert.AreEqual(0, Run("new", "Keyboard-60", "-o", _root, "--vendor", "RGB.NET", "--model", "K1 / Pro").Code);
        DeviceLayout layout = DeviceLayoutSerializer.Load(target);
        Assert.AreEqual(("RGB.NET K1 / Pro", "RGB.NET", "K1 / Pro"), (layout.Name, layout.Vendor, layout.Model));
        Assert.HasCount(61, layout.Leds);
    }

    [TestMethod]
    public void NewErrorsTest()
        => Assert.AreEqual((1, "", "'keyboard-40' is not a preset. The presets are: keyboard, keyboard-tkl, keyboard-60, mouse, strip, fan, matrix, generic.\n"),
                           Run("new", "keyboard-40", "-o", _root));

    [TestMethod]
    public void GuideTest()
    {
        Assert.IsTrue(LayoutGuide.TryGetTopic("skill", out string skill));
        Assert.AreEqual((0, skill, ""), Run("guide"));

        Assert.IsTrue(LayoutGuide.TryGetTopic("keyboards", out string keyboards));
        Assert.AreEqual((0, keyboards, ""), Run("guide", "Keyboards"));

        Assert.AreEqual((1, "", "'mice' is not a topic. The topics are: skill, format, keyboards, devices.\n"), Run("guide", "mice"));
    }

    [TestMethod]
    public void SkillTest()
    {
        string skill = Path.Combine(_root, "skills", "rgbnet-layout");
        Assert.AreEqual((0, $"Wrote the skill to {skill}: SKILL.md, references/format.md, references/keyboards.md, references/devices.md.\n", ""),
                        Run("skill", Path.Combine(_root, "skills")));

        foreach (LayoutGuideFile file in LayoutGuide.Files)
            Assert.AreEqual(file.Text, File.ReadAllText(Path.Combine(skill, file.Path)));

        Assert.AreEqual((1, "", $"{Path.Combine(skill, "SKILL.md")}: error: The skill exists already. Use --force to overwrite it.\n"), Run("skill", Path.Combine(_root, "skills")));
        Assert.AreEqual(0, Run("skill", Path.Combine(_root, "skills"), "--force").Code);
    }

    [TestMethod]
    public void CheckTest()
    {
        string valid = Write("Valid.json", VALID);
        Assert.AreEqual((0, "Checked 1 file: 0 errors, 0 warnings.\n", ""), Run("check", valid));

        string warning = Write("Warning.json", WARNING);
        (int code, string output, _) = Run("check", warning);
        Assert.AreEqual(0, code);
        Assert.Contains($"{warning}(1,34): warning: 'Keyboard_Escap' is not a LED id", output);
        Assert.EndsWith("Checked 1 file: 0 errors, 1 warning.\n", output);
    }

    [TestMethod]
    public void CheckErrorsTest()
    {
        Write("Valid.json", VALID);
        string invalid = Write("Invalid.xml", INVALID_XML);
        Write("Other.txt", "nothing");
        string missing = Path.Combine(_root, "Missing.json");

        // Directories are searched for JSON and XML files
        (int code, string output, _) = Run("check", _root, missing);
        Assert.AreEqual(1, code);
        Assert.Contains($"{missing}: error: The file does not exist.", output);
        Assert.Contains($"{invalid}(1,10): error: 'wide' is not a valid value for 'Width'.", output);
        Assert.EndsWith("Checked 2 files: 2 errors, 0 warnings.\n", output);

        // Unknown options are no files
        (code, _, string error) = Run("check", invalid, "--variant", "ISO");
        Assert.AreEqual(1, code);
        Assert.Contains("'--variant' is not an option of this command. check checks the layout and all of its variants.", error);
        Assert.Contains("'--frm' is not an option of this command.", Run("convert", invalid, "--frm", "kle").Error);
    }

    [TestMethod]
    public void CheckJsonTest()
    {
        string warning = Write("Warning.json", WARNING);
        (int code, string output, _) = Run("check", warning, "--json");

        Assert.AreEqual(0, code);
        using JsonDocument document = JsonDocument.Parse(output);
        JsonElement problem = document.RootElement.EnumerateArray().Single();
        Assert.AreEqual(warning, problem.GetProperty("file").GetString());
        Assert.AreEqual("Keyboard_Escap", problem.GetProperty("led").GetString());
    }

    [TestMethod]
    public void InspectTest()
    {
        string path = Write("Valid.json", VALID);

        Assert.AreEqual((0, "id\tx\ty\tw\th\tshape\nKeyboard_A\t0\t0\t19.05\t19.05\tRectangle\n", ""), Run("inspect", path));
        Assert.AreEqual((0, "id\tx\ty\tw\th\tshape\nKeyboard_A\t5\t0\t19.05\t19.05\tRectangle\n", ""), Run("inspect", path, "--variant", "iso"));

        // A missing variant shows the layout
        Assert.AreEqual((0, "id\tx\ty\tw\th\tshape\nKeyboard_A\t0\t0\t19.05\t19.05\tRectangle\n", "The layout has no variant for JIS, the LEDs of the layout are listed.\n"),
                        Run("inspect", path, "--variant", "JIS"));

        (int code, string output, string error) = Run("inspect", path, "--variant", "Unknown");
        Assert.AreEqual((1, ""), (code, output));
        Assert.StartsWith("'Unknown' is not a keyboard layout. Valid layouts are: ANSI, ISO,", error);

        string invalid = Write("Invalid.xml", INVALID_XML);
        Assert.AreEqual((1, "", $"{invalid}(1,10): error: 'wide' is not a valid value for 'Width'.\n"), Run("inspect", invalid));

        // The USB ids are a note, the table stays the same
        string withUsbIds = Write("UsbIds.json", """{ "format": 2, "usbIds": [ "1532:0257" ], "leds": [ { "id": "Keyboard_A", "x": 0, "y": 0 } ] }""");
        Assert.AreEqual((0, "id\tx\ty\tw\th\tshape\nKeyboard_A\t0\t0\t19.05\t19.05\tRectangle\n", "The layout fits the USB id 1532:0257.\n"), Run("inspect", withUsbIds));
    }

    [TestMethod]
    public void RenderTest()
    {
        string path = Write("Valid.json", VALID);

        // Next to the layout, 19.05 mm and the margin
        string png = Path.Combine(_root, "Valid.render.png");
        Assert.AreEqual((0, $"Rendered 1 LED to {png}, 71 x 71 px at 2 px per mm.\n", ""), Run("render", path, "--scale", "2"));
        Assert.IsTrue(File.Exists(png));

        string variant = Path.Combine(_root, "Valid-ISO.render.png");
        Assert.AreEqual((0, $"Rendered 1 LED to {variant}, 81 x 71 px at 2 px per mm.\n", ""), Run("render", path, "--scale", "2", "--variant", "iso"));
        Assert.IsTrue(File.Exists(variant));

        string svg = Path.Combine(_root, "Out.SVG");
        Assert.AreEqual((0, $"Rendered 1 LED to {svg}, 71 x 71 px at 2 px per mm.\n", "The layout has no variant for JIS, the LEDs of the layout are drawn.\n"),
                        Run("render", path, "--scale", "2", "--variant", "JIS", "-o", svg, "--no-labels", "--no-images"));
        StringAssert.Contains(File.ReadAllText(svg), "<svg");

        // A photo instead of the image of the device
        string sized = Write("Sized.json", """{ "format": 2, "w": 20, "h": 20, "leds": [ { "id": "Keyboard_A", "x": 0, "y": 0 } ] }""");
        string photo = Path.Combine(_root, "Photo.png");
        File.Copy(png, photo);
        string overlay = Path.Combine(_root, "Overlay.svg");
        Assert.AreEqual((0, $"Rendered 1 LED to {overlay}, 72 x 72 px at 2 px per mm.\n", ""), Run("render", sized, "--scale", "2", "-o", overlay, "--image", photo));
        StringAssert.Contains(File.ReadAllText(overlay), "<image");
    }

    [TestMethod]
    public void RenderProblemsTest()
    {
        const string OVERLAP = """
                               { "format": 2, "leds": [ { "id": "Keyboard_A", "x": 0, "y": 0 }, { "id": "Keyboard_B", "x": 10, "y": 0 } ],
                                 "variants": { "ISO": { "leds": [ { "id": "Keyboard_B", "x": 20, "y": 0 } ] } } }
                               """;
        string path = Write("Overlap.json", OVERLAP);

        // The problems are listed like by check
        (int code, string output, _) = Run("render", path, "--scale", "1");
        Assert.AreEqual(0, code);
        Assert.Contains($"{path}(1,74): warning: The LED 'Keyboard_B' overlaps 'Keyboard_A'.\n", output);
        Assert.EndsWith(" 1 LED with problems is red.\n", output);

        // The variant moves the LED, the problem of the base is not the variant's
        (code, output, _) = Run("render", path, "--scale", "1", "--variant", "ISO");
        Assert.AreEqual(0, code);
        Assert.EndsWith("at 1 px per mm.\n", output);
    }

    [TestMethod]
    public void RenderErrorsTest()
    {
        string path = Write("Valid.json", VALID);

        Assert.AreEqual((1, "", $"{Path.Combine(_root, "Out.bmp")}: error: The output has to be a .png or .svg file.\n"),
                        Run("render", path, "-o", Path.Combine(_root, "Out.bmp")));
        Assert.AreEqual((1, "", "The scale has to be a number larger than 0.\n"), Run("render", path, "--scale", "0"));
        Assert.StartsWith("'Unknown' is not a keyboard layout.", Run("render", path, "--variant", "Unknown").Error);

        string missing = Path.Combine(_root, "Missing.json");
        Assert.AreEqual((1, "", $"{missing}: error: The file does not exist.\n"), Run("render", missing));
        Assert.AreEqual((1, "", $"{missing}: error: The image does not exist.\n"), Run("render", path, "--image", missing));

        // Nothing is written if the layout cannot be loaded or the image would be too large
        string invalid = Write("Invalid.xml", INVALID_XML);
        Assert.AreEqual((1, "", $"{invalid}(1,10): error: 'wide' is not a valid value for 'Width'.\n"), Run("render", invalid));
        Assert.IsFalse(File.Exists(Path.Combine(_root, "Invalid.render.png")));

        (int code, _, string error) = Run("render", path, "--scale", "1000");
        Assert.AreEqual(1, code);
        Assert.StartsWith($"{Path.Combine(_root, "Valid.render.png")}: error: The image would be 19082 x 19082 px", error);
        Assert.IsFalse(File.Exists(Path.Combine(_root, "Valid.render.png")));
    }

    [TestMethod]
    public void RenderDoesNotReplaceImagesTest()
    {
        string path = Write("Model.json", """
                                          { "format": 2, "image": "Model.png", "images": { "White": "White.png" }, "leds": [ { "id": "Keyboard_A", "x": 0, "y": 0, "image": "Keys/A.png" } ],
                                            "variants": { "ISO": { "leds": [ { "id": "Keyboard_B", "x": 20, "y": 0, "images": { "DE": "Keys/B.png" } } ] } } }
                                          """);
        string photo = Write("Photo.png", "photo");

        foreach (string image in (string[])["Model.png", "white.PNG", Path.Combine("Keys", "A.png"), Path.Combine("Keys", "B.png")])
        {
            string output = Path.Combine(_root, image);
            if (OperatingSystem.IsLinux() && (image == "white.PNG")) continue;

            // The missing images are warnings of the check
            (int code, _, string error) = Run("render", path, "-o", output);
            Assert.AreEqual((1, $"{output}: error: The layout uses this file as an image. Choose another output with -o.\n"), (code, error));
            Assert.IsFalse(File.Exists(output));
        }

        (int photoCode, _, string photoError) = Run("render", path, "-o", photo, "--image", photo);
        Assert.AreEqual((1, $"{photo}: error: The layout uses this file as an image. Choose another output with -o.\n"), (photoCode, photoError));
        Assert.AreEqual("photo", File.ReadAllText(photo));
    }

    [TestMethod]
    public void ConvertKleTest()
    {
        string kle = Write("Keyboard.json", """[["Esc", "?!"]]""");
        Assert.AreEqual((1, "", $"{kle}: error: The layout would overwrite the KLE file. Use another --output or --model.\n"), Run("convert", "--from", "kle", kle));

        // The model is the name of the file
        string map = Write("Map.json", """{ "?!": "Keyboard_Function" } // Fn on this one""");
        string target = Path.Combine(_root, "K1 - Pro.json");
        Assert.AreEqual((0, $"{kle} -> {target}\n", ""), Run("convert", "--from", "kle", kle, "--model", "K1 / Pro", "--vendor", "RGB.NET", "--map", map));

        DeviceLayout layout = DeviceLayoutSerializer.Load(target);
        Assert.AreEqual(("RGB.NET", "K1 / Pro"), (layout.Vendor, layout.Model));
        CollectionAssert.AreEqual(new[] { "Keyboard_Escape", "Keyboard_Function" }, layout.Leds.Select(x => x.Id).ToArray());

        // Warnings like by check, the raw data as well
        string raw = Write("Raw.txt", """["Esc", "?!"]""");
        (int code, string output, string error) = Run("convert", "--from", "kle", raw);
        Assert.AreEqual((0, ""), (code, error));
        Assert.AreEqual($"{raw}(1,9): warning: The key '?!' has no known legend, it is Keyboard_Custom1. Use a LED id as legend or map the legend to one.\n"
                      + $"{raw} -> {Path.Combine(_root, "Raw.json")}\n", output);

        (code, _, error) = Run("convert", "--from", "kle", raw);
        Assert.AreEqual((1, $"{Path.Combine(_root, "Raw.json")}: error: The file exists already. Use --force to overwrite it.\n"), (code, error));
    }

    [TestMethod]
    public void ConvertKleErrorsTest()
    {
        string kle = Write("Keyboard.txt", """["Esc" "F1"]""");
        Assert.AreEqual((1, "", $"{kle}(1,8): error: Expected ',', not '\"'.\n"), Run("convert", "--from", "kle", kle));

        string map = Write("Map.json", """[ "Keyboard_Function" ]""");
        Assert.AreEqual((1, "", $"{map}: error: The map has to be a JSON object with legends and LED ids, like {{ \"Fn\": \"Keyboard_Function\" }}.\n"),
                        Run("convert", "--from", "kle", kle, "--map", map));

        string xml = Write("Layout.xml", Xml("Layout", ""));
        Assert.AreEqual((1, "", "--map, --vendor and --model are only used with --from kle.\n"), Run("convert", xml, "--model", "K1"));
        Assert.AreEqual(1, Run("convert", "--from", "json", xml).Code);
        Assert.IsFalse(File.Exists(Path.Combine(_root, "Layout.json")));
    }

    [TestMethod]
    public void IdsTest()
    {
        Assert.AreEqual((0, "Mouse1\nMouse10..Mouse19\nMouse100..Mouse128\n", ""), Run("ids", "Mouse1"));
        Assert.AreEqual(LedIdCatalog.Names.Count, Run("ids", "--all").Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
    }

    [TestMethod]
    public void SchemaTest()
    {
        // Run normalizes the output, the embedded schema has the line endings of the checkout
        Assert.AreEqual((0, LayoutSchema.Text.ReplaceLineEndings("\n"), ""), Run("schema"));

        string path = Path.Combine(_root, "schema.json");
        Assert.AreEqual(0, Run("schema", "-o", path).Code);
        Assert.AreEqual(LayoutSchema.Text, File.ReadAllText(path));

        File.WriteAllText(path, "old");
        Assert.AreEqual((1, "", $"{path}: error: The file exists already. Use --force to overwrite it.\n"), Run("schema", "-o", path));
        Assert.AreEqual("old", File.ReadAllText(path));
        Assert.AreEqual(0, Run("schema", "-o", path, "--force").Code);
        Assert.AreEqual(LayoutSchema.Text, File.ReadAllText(path));

        // Nothing escapes, the error is written
        Assert.AreEqual(1, Run("schema", "-o", _root, "--force").Code);
    }

    [TestMethod]
    public void ConvertTest()
    {
        Write("K1-ANSI.xml", Xml("ANSI", """<Led Id="Keyboard_A"><X>0</X><Y>0</Y></Led><Led Id="Keyboard_B" />"""));
        Write("K1-ISO.xml", Xml("ISO", """<Led Id="Keyboard_A"><X>0</X><Y>0</Y></Led><Led Id="Keyboard_NonUsTilde" />"""));
        Write("Other.json", VALID);
        string target = Path.Combine(_root, "K1.json");

        (int code, string output, string error) = Run("convert", Path.Combine(_root, "K1-ANSI.xml"), Path.Combine(_root, "K1-ISO.xml"));
        Assert.AreEqual((0, ""), (code, error));
        Assert.AreEqual($"""
                         K1-ANSI.xml, K1-ISO.xml -> {target}
                           Merged 'K1-ANSI', 'K1-ISO' with the variants ISO.
                           The name of 'K1-ANSI' is kept, 'K1-ISO' is named 'ISO'.

                         """.ReplaceLineEndings("\n"), output);

        DeviceLayout layout = DeviceLayoutSerializer.Load(target);
        CollectionAssert.AreEqual(new[] { "Keyboard_A", "Keyboard_NonUsTilde" }, layout.GetVariant(KeyboardLayoutType.ISO).Leds.Select(x => x.Id).ToArray());

        // Existing files are kept
        (code, _, error) = Run("convert", _root);
        Assert.AreEqual(1, code);
        Assert.AreEqual($"{target}: error: The file exists already. Use --force to overwrite it.\n", error);

        Assert.AreEqual(0, Run("convert", _root, "--force").Code);
    }

    [TestMethod]
    public void ConvertToDirectoryTest()
    {
        string source = Write("K1.xml", Xml("K1", """<Led Id="Keyboard_A"><X>0</X><Y>0</Y></Led>"""));
        string output = Path.Combine(_root, "Out");

        Assert.AreEqual(0, Run("convert", source, "-o", output).Code);
        Assert.AreEqual("K1", DeviceLayoutSerializer.Load(Path.Combine(output, "K1.json")).Name);
    }

    [TestMethod]
    public void ConvertErrorsTest()
    {
        string json = Write("Valid.xml", VALID);
        string invalid = Write("Invalid.xml", INVALID_XML);

        (int code, _, string error) = Run("convert", json, invalid, Path.Combine(_root, "Missing.xml"));

        Assert.AreEqual(1, code);
        Assert.AreEqual($"""
                         {Path.Combine(_root, "Missing.xml")}: error: The file does not exist.
                         {json}: error: The layout is already in the JSON format.
                         {invalid}(1,10): error: 'wide' is not a valid value for 'Width'.

                         """.ReplaceLineEndings("\n"), error);
        Assert.IsFalse(File.Exists(Path.Combine(_root, "Valid.json")));
    }

    [TestMethod]
    public void ConvertKeepsWrittenLayoutsTest()
    {
        const string LEDS = """<Led Id="Keyboard_A"><X>0</X><Y>0</Y></Led>""";
        string output = Path.Combine(_root, "Out");
        string target = Path.Combine(output, "K1.json");

        // Not even with --force
        string first = Write("First.txt", """["A"]""");
        string second = Write("Second.txt", """["B"]""");
        (int code, string text, string error) = Run("convert", "--from", "kle", first, second, "--model", "K1", "-o", output, "--force");
        Assert.AreEqual((1, $"{first} -> {target}\n"), (code, text));
        Assert.AreEqual($"{target}: error: The layout of '{second}' is not written, '{first}' was converted to the same file. Convert them one after the other with different outputs or names.\n", error);
        Assert.AreEqual("Keyboard_A", DeviceLayoutSerializer.Load(target).Leds[0].Id);

        // The same names in two directories
        Directory.CreateDirectory(Path.Combine(_root, "A"));
        Directory.CreateDirectory(Path.Combine(_root, "B"));
        string a = Write(Path.Combine("A", "K1.xml"), Xml("A", LEDS));
        string b = Write(Path.Combine("B", "K1.xml"), Xml("B", LEDS));
        (code, text, error) = Run("convert", a, b, "-o", output, "--force");
        Assert.AreEqual((1, $"K1.xml -> {target}\n"), (code, text));
        Assert.StartsWith($"{target}: error: The layout of '{b}' is not written, '{a}' was converted to the same file.", error);
        Assert.AreEqual("A", DeviceLayoutSerializer.Load(target).Name);

        // A file named twice is converted once
        Assert.AreEqual((0, $"K1.xml -> {target}\n", ""), Run("convert", a, Path.Combine(_root, "A"), "-o", output, "--force"));
    }

    [TestMethod]
    public void ConvertKeepsKleFilesTest()
    {
        string first = Write("First.json", """["A"]""");
        string second = Write("Second.json", """["B"]""");

        // The layout of the first file would be the second one
        (int code, string output, string error) = Run("convert", "--from", "kle", first, second, "--model", "Second", "--force");
        Assert.AreEqual((1, ""), (code, output));
        Assert.StartsWith($"{second}: error: The layout would overwrite the KLE file.", error);
        Assert.AreEqual("""["B"]""", File.ReadAllText(second));
    }

    [TestMethod]
    public void ConvertImagesTest()
    {
        string absolute = Path.Combine(_root, "Absolute.png");
        string source = Path.Combine(_root, "Source");
        Directory.CreateDirectory(Path.Combine(source, "Images"));
        File.WriteAllText(Path.Combine(source, "Images", "K1.png"), "");

        Write(Path.Combine("Source", "K1.xml"), $"""
                                                 <Device>
                                                   <Leds>
                                                     <Led Id="Keyboard_A"><CustomData><LogicalLayouts><LogicalLayout Image="A.png" /><LogicalLayout Name="DE" Image="../DE/A.png" /></LogicalLayouts></CustomData></Led>
                                                     <Led Id="Keyboard_B"><CustomData><LogicalLayouts><LogicalLayout Image="https://example.com/B.png" /></LogicalLayouts></CustomData></Led>
                                                     <Led Id="Keyboard_C"><CustomData><LogicalLayouts><LogicalLayout Image="{absolute}" /></LogicalLayouts></CustomData></Led>
                                                   </Leds>
                                                   <CustomData><DeviceImage>Images/K1.png</DeviceImage></CustomData>
                                                 </Device>
                                                 """);

        string output = Path.Combine(_root, "Out");
        Assert.AreEqual((0, $"K1.xml -> {Path.Combine(output, "K1.json")}\n", ""), Run("convert", source, "-o", output));

        DeviceLayout layout = DeviceLayoutSerializer.Load(Path.Combine(output, "K1.json"));
        Assert.AreEqual("../Source/Images/K1.png", layout.Image);
        Assert.AreEqual("../Source/A.png", layout.Leds[0].Image);
        Assert.AreEqual("../DE/A.png", layout.Leds[0].Images["DE"]);
        Assert.AreEqual("https://example.com/B.png", layout.Leds[1].Image);
        Assert.AreEqual(absolute, layout.Leds[2].Image);
        Assert.DoesNotContain("K1.png", Run("check", Path.Combine(output, "K1.json")).Output);

        // Nothing changes in the same directory
        Assert.AreEqual(0, Run("convert", source).Code);
        Assert.AreEqual("Images/K1.png", DeviceLayoutSerializer.Load(Path.Combine(source, "K1.json")).Image);
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public void ConvertImagesToAnotherDriveTest()
    {
        const string LEDS = """<Led Id="Keyboard_A"><X>0</X><Y>0</Y></Led>""";
        string file = Write("K1.xml", $"<Device><Leds>{LEDS}</Leds><CustomData><DeviceImage>K1.png</DeviceImage></CustomData></Device>");
        string withoutImages = Write("K2.xml", $"<Device><Leds>{LEDS}</Leds></Device>");

        // The same directory with a prefix has another root, like another drive
        string output = $@"\\?\{Path.Combine(_root, "Out")}";
        (int code, string text, string error) = Run("convert", file, withoutImages, "-o", output);

        Assert.AreEqual((0, ""), (code, error));
        Assert.EndsWith($"\n{file}: warning: The images are on another drive than the output, so their paths are not changed. Copy them to the output, they have to be relative to the layout.\n", text);
        Assert.AreEqual("K1.png", DeviceLayoutSerializer.Load(Path.Combine(_root, "Out", "K1.json")).Image);
    }

    [TestMethod]
    public void ConvertMapErrorsTest()
    {
        string kle = Write("Keyboard.txt", """["Esc"]""");

        string map = Write("Map.json", """{ "Fn": "Keyboard_Function", "Fn": "Keyboard_Escape" }""");
        Assert.AreEqual((1, "", $"{map}: error: The map has the legend 'Fn' more than once.\n"), Run("convert", "--from", "kle", kle, "--map", map));

        map = Write("Map.json", """{ "\uD800": "Keyboard_Function" }""");
        (int code, _, string error) = Run("convert", "--from", "kle", kle, "--map", map);
        Assert.AreEqual(1, code);
        Assert.StartsWith($"{map}: error: The map has to be a JSON object with legends and LED ids", error);
    }

    #endregion
}
