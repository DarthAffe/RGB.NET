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
        Assert.AreEqual((0, LayoutSchema.Text, ""), Run("schema"));

        string path = Path.Combine(_root, "schema.json");
        Assert.AreEqual(0, Run("schema", "-o", path).Code);
        Assert.AreEqual(LayoutSchema.Text, File.ReadAllText(path));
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

    #endregion
}
