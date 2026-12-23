using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipelines;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using RGB.NET.Core;
using RGB.NET.Layout.Authoring;

namespace RGB.NET.Layout.Tool.Tests;

[TestClass]
public class LayoutMcpServerTest
{
    #region Constants

    private const string VALID = """{ "format": 2, "w": 50, "h": 20, "leds": [ { "id": "Keyboard_A", "x": 0, "y": 0 } ], "variants": { "ISO": { "leds": [ { "id": "Keyboard_A", "x": 5, "y": 0 } ] } } }""";
    private const string WARNING = """{ "format": 2, "leds": [ { "id": "Keyboard_Escap", "x": 0, "y": 0 } ] }""";
    private const string INVALID = """{ "format": 2, "leds": [ { "id": "Keyboard_A", "x": } ] }""";
    private const string XML = "<Device><Name>K1</Name><Type>Keyboard</Type><Model>K1</Model><Width>100</Width><Height>50</Height><Leds><Led Id=\"Keyboard_A\"><X>0</X><Y>0</Y></Led></Leds></Device>";

    #endregion

    #region Properties & Fields

    private string _root;
    private CancellationTokenSource _cancellation;
    private Task _server;
    private McpClient _client;

    #endregion

    #region Setup

    // The client talks to the server through pipes, like stdin and stdout
    [TestInitialize]
    public async Task Initialize()
    {
        _root = Path.Combine(Path.GetTempPath(), $"RGB.NET.Layout.Tool.Tests.{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);

        Pipe toServer = new();
        Pipe toClient = new();
        _cancellation = new CancellationTokenSource();
        _server = LayoutMcpServer.RunAsync(new StreamServerTransport(toServer.Reader.AsStream(), toClient.Writer.AsStream(), LayoutMcpServer.NAME), _cancellation.Token);
        _client = await McpClient.CreateAsync(new StreamClientTransport(toServer.Writer.AsStream(), toClient.Reader.AsStream()));
    }

    [TestCleanup]
    public async Task Cleanup()
    {
        await _client.DisposeAsync();
        await _cancellation.CancelAsync();
        try
        {
            await _server;
        }
        catch (OperationCanceledException)
        {
            // Stopped
        }

        _cancellation.Dispose();
        Directory.Delete(_root, true);
    }

    #endregion

    #region Helper

    private async Task<CallToolResult> Call(string tool, params (string Name, object Value)[] arguments)
        => await _client.CallToolAsync(tool, arguments.ToDictionary(x => x.Name, x => x.Value));

    private async Task<string> CallText(string tool, params (string Name, object Value)[] arguments)
    {
        CallToolResult result = await Call(tool, arguments);
        Assert.AreNotEqual(true, result.IsError, Text(result));
        return Text(result);
    }

    private async Task<string> CallError(string tool, params (string Name, object Value)[] arguments)
    {
        CallToolResult result = await Call(tool, arguments);
        Assert.IsTrue(result.IsError, Text(result));

        // The SDK names the tool before the message
        string text = Text(result);
        string prefix = $"An error occurred invoking '{tool}': ";
        Assert.StartsWith(prefix, text);
        return text[prefix.Length..];
    }

    private static string Text(CallToolResult result) => string.Join('\n', result.Content.OfType<TextContentBlock>().Select(x => x.Text)).ReplaceLineEndings("\n");

    private string Write(string name, string content)
    {
        string path = Path.Combine(_root, name);
        File.WriteAllText(path, content);
        return path;
    }

    #endregion

    #region Tests

    [TestMethod]
    public async Task ServerTest()
    {
        Assert.AreEqual(LayoutMcpServer.NAME, _client.ServerInfo.Name);
        Assert.Contains("Read the guide", _client.ServerInstructions);

        IList<McpClientTool> tools = await _client.ListToolsAsync();
        CollectionAssert.AreEquivalent(new[] { "check", "convert", "guide", "ids", "inspect", "new", "render" }, tools.Select(x => x.Name).ToArray());

        // Only new and convert write files, they don't delete anything
        foreach (McpClientTool tool in tools)
        {
            ToolAnnotations annotations = tool.ProtocolTool.Annotations;
            Assert.AreEqual(tool.Name is not ("new" or "convert"), annotations.ReadOnlyHint, tool.Name);

            // Writing with force replaces files
            if (annotations.ReadOnlyHint == false)
                Assert.AreEqual((true, false), (annotations.DestructiveHint, annotations.IdempotentHint), tool.Name);
            Assert.IsFalse(annotations.OpenWorldHint, tool.Name);
            Assert.IsFalse(string.IsNullOrWhiteSpace(tool.Description), tool.Name);
        }

        // The parameters are described and optional
        McpClientTool render = tools.First(x => x.Name == "render");
        Assert.IsTrue(render.JsonSchema.GetProperty("properties").GetProperty("variant").TryGetProperty("description", out _));
        Assert.IsFalse(render.JsonSchema.TryGetProperty("required", out System.Text.Json.JsonElement required) && (required.GetArrayLength() > 0));
    }

    [TestMethod]
    public async Task ResourcesTest()
    {
        IList<McpClientResource> resources = await _client.ListResourcesAsync();
        CollectionAssert.AreEquivalent(LayoutGuide.Topics.Select(x => LayoutMcpServer.GUIDE_URI + x).Append(LayoutMcpServer.SCHEMA_URI).ToArray(),
                                       resources.Select(x => x.Uri).ToArray());

        LayoutGuide.TryGetTopic("format", out string format);
        ReadResourceResult result = await _client.ReadResourceAsync(LayoutMcpServer.GUIDE_URI + "format");
        TextResourceContents contents = (TextResourceContents)result.Contents.Single();
        Assert.AreEqual(format, contents.Text);
        Assert.AreEqual("text/markdown", contents.MimeType);

        result = await _client.ReadResourceAsync(LayoutMcpServer.SCHEMA_URI);
        Assert.AreEqual(LayoutSchema.Text, ((TextResourceContents)result.Contents.Single()).Text);
    }

    [TestMethod]
    public async Task CheckTest()
    {
        Assert.AreEqual("0 errors, 0 warnings. The layout has 1 LED and the variants ISO.", await CallText("check", ("text", VALID)));

        string file = Write("Warning.json", WARNING);
        Assert.AreEqual($"{file}(1,34): warning: 'Keyboard_Escap' is not a LED id of this version of RGB.NET, the LED is skipped when the layout is applied. Did you mean 'Keyboard_Escape'?\n"
                      + "0 errors, 1 warning. The layout has 1 LED.", await CallText("check", ("file", file)));

        // Errors of the layout are the result, not a failed call
        StringAssert.StartsWith(await CallText("check", ("text", INVALID)), "text(1,");

        Assert.AreEqual("Give the layout either as file or as text.", await CallError("check"));
        Assert.AreEqual("Give the layout either as file or as text.", await CallError("check", ("file", file), ("text", VALID)));
        Assert.AreEqual("missing.json: error: The file does not exist.", await CallError("check", ("file", "missing.json")));

        // Empty strings are not set
        Assert.StartsWith("0 errors", await CallText("check", ("file", ""), ("text", VALID)));
    }

    [TestMethod]
    public async Task InspectTest()
    {
        Assert.AreEqual(LayoutInspector.ToTable(DeviceLayoutSerializer.Load(new MemoryStream(Encoding.UTF8.GetBytes(VALID))).GetVariant(KeyboardLayoutType.ISO)).ReplaceLineEndings("\n"),
                        await CallText("inspect", ("text", VALID), ("variant", "iso")));

        Assert.StartsWith("The layout has no variant for JIS, the LEDs of the layout are listed.\n", await CallText("inspect", ("text", VALID), ("variant", "JIS")));
        Assert.AreEqual("'Q' is not a keyboard layout. Valid layouts are: ANSI, ISO, JIS, ABNT, KS.", await CallError("inspect", ("text", VALID), ("variant", "Q")));
        Assert.StartsWith("text(1,", await CallError("inspect", ("text", INVALID)));

        Assert.AreEqual("The layout fits the USB id 1532:0257.\nid\tx\ty\tw\th\tshape\n",
                        await CallText("inspect", ("text", """{ "format": 2, "usbIds": [ "1532:0257" ] }""")));
    }

    [TestMethod]
    public async Task RenderTest()
    {
        CallToolResult result = await Call("render", ("text", WARNING), ("scale", 4));
        Assert.AreNotEqual(true, result.IsError, Text(result));

        // The image to look at and what is wrong with it
        ImageContentBlock image = result.Content.OfType<ImageContentBlock>().Single();
        Assert.AreEqual("image/png", image.MimeType);
        CollectionAssert.AreEqual(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }, image.DecodedData.ToArray()[..4]);
        Assert.AreEqual("text(1,34): warning: 'Keyboard_Escap' is not a LED id of this version of RGB.NET, the LED is skipped when the layout is applied. Did you mean 'Keyboard_Escape'?\n"
                      + "Rendered 1 LED, 109 x 109 px at 4 px per mm. 1 LED with problems is red.", Text(result));

        Assert.StartsWith("The layout has no variant for JIS, the LEDs of the layout are drawn.", Text(await Call("render", ("text", VALID), ("variant", "JIS"))));
        Assert.AreEqual("The scale has to be a number larger than 0.", await CallError("render", ("text", VALID), ("scale", 0)));
        Assert.AreEqual("photo.png: error: The image does not exist.", await CallError("render", ("text", VALID), ("image", "photo.png")));
        Assert.StartsWith("The image would be", await CallError("render", ("text", VALID), ("scale", 1000)));
    }

    [TestMethod]
    public async Task IdsTest()
    {
        Assert.AreEqual("Keyboard_Escape", await CallText("ids", ("filter", "keyboard_esc")));
        Assert.AreEqual("No LED id contains 'nothing'.", await CallText("ids", ("filter", "nothing")));
        Assert.IsGreaterThan(100, (await CallText("ids", ("filter", "ledstripe"), ("all", true))).Split('\n').Length);
    }

    [TestMethod]
    public async Task NewTest()
    {
        // The presets without one
        StringAssert.StartsWith(await CallText("new"), "keyboard ");

        // The layout as text
        string text = await CallText("new", ("preset", "mouse"), ("vendor", "RGB.NET"), ("model", "M1"));
        DeviceLayout layout = DeviceLayoutSerializer.Load(new MemoryStream(Encoding.UTF8.GetBytes(text)));
        Assert.AreEqual(("RGB.NET", "M1", RGBDeviceType.Mouse), (layout.Vendor, layout.Model, layout.Type));

        // Or written to a directory, not overwritten without force
        string path = Path.Combine(_root, "M1.json");
        Assert.StartsWith($"Created {path} from the preset mouse.", await CallText("new", ("preset", "mouse"), ("model", "M1"), ("output", _root)));
        Assert.IsTrue(File.Exists(path));
        Assert.AreEqual($"{path}: error: The file exists already. Use force to overwrite it.", await CallError("new", ("preset", "mouse"), ("model", "M1"), ("output", _root)));
        await CallText("new", ("preset", "strip"), ("output", path), ("force", true));
        Assert.AreEqual(RGBDeviceType.LedStripe, DeviceLayoutSerializer.Load(path).Type);

        Assert.StartsWith("'nope' is not a preset.", await CallError("new", ("preset", "nope")));
    }

    [TestMethod]
    public async Task ConvertXmlTest()
    {
        // As text
        string text = await CallText("convert", ("text", XML));
        Assert.StartsWith("text -> K1.json:\n{", text);
        Assert.AreEqual("K1", DeviceLayoutSerializer.Load(new MemoryStream(Encoding.UTF8.GetBytes(text["text -> K1.json:\n".Length..]))).Model);

        // ANSI and ISO files are merged
        string ansi = Write("K1-ANSI.xml", XML);
        string iso = Write("K1-ISO.xml", XML.Replace("<X>0</X>", "<X>5</X>"));
        string output = await CallText("convert", ("files", new[] { ansi, iso }), ("output", _root));
        Assert.StartsWith($"K1-ANSI.xml, K1-ISO.xml -> {Path.Combine(_root, "K1.json")}", output);
        Assert.IsTrue(DeviceLayoutSerializer.Load(Path.Combine(_root, "K1.json")).Variants.ContainsKey(KeyboardLayoutType.ISO));

        Assert.AreEqual("Give either files or text to convert.", await CallError("convert"));
        Assert.AreEqual("text: error: The layout is already in the JSON format.", await CallError("convert", ("text", VALID)));
        Assert.AreEqual("vendor, model and map are only used with from kle.", await CallError("convert", ("text", XML), ("model", "K2")));
        Assert.AreEqual("'csv' is not a format to convert from, it is either xml or kle.", await CallError("convert", ("from", "csv"), ("text", XML)));
    }

    [TestMethod]
    public async Task ConvertErrorsTest()
    {
        const string BAD_UNIT = "<Device><LedUnitWidth>0</LedUnitWidth><Leds><Led Id=\"Keyboard_A\" /></Leds></Device>";

        // One broken file does not hide the others
        string good = Write("Good.xml", XML);
        string bad = Write("Bad.xml", BAD_UNIT);
        string missing = Path.Combine(_root, "Missing.xml");
        string output = Path.Combine(_root, "Out");

        string text = await CallText("convert", ("files", new[] { bad, missing, good }), ("output", output));
        Assert.Contains($"{missing}: error: The file does not exist.\n", text);
        Assert.Contains($"{bad}: error: The width of the unit has to be a finite number bigger than 0.\n", text);
        Assert.Contains($"Good.xml -> {Path.Combine(output, "Good.json")}", text);
        Assert.IsTrue(File.Exists(Path.Combine(output, "Good.json")));

        // It only fails if nothing was converted
        Assert.AreEqual($"{bad}: error: The width of the unit has to be a finite number bigger than 0.", await CallError("convert", ("files", new[] { bad })));
        Assert.AreEqual("text: error: The width of the unit has to be a finite number bigger than 0.", await CallError("convert", ("text", BAD_UNIT)));
        Assert.AreEqual($"{missing}: error: The file does not exist.", await CallError("convert", ("files", new[] { missing })));
        Assert.AreEqual("There are no files to convert.", await CallError("convert", ("files", new[] { output })));

        // Existing files are kept, written ones are reported
        string other = Write("Other.xml", XML);
        text = await CallText("convert", ("files", new[] { good, other }), ("output", output));
        Assert.Contains($"{Path.Combine(output, "Good.json")}: error: The file exists already. Use force to overwrite it.\n", text);
        Assert.Contains($"Other.xml -> {Path.Combine(output, "Other.json")}", text);
    }

    [TestMethod]
    public async Task ConvertDirectoriesTest()
    {
        Directory.CreateDirectory(Path.Combine(_root, "A"));
        Directory.CreateDirectory(Path.Combine(_root, "B"));
        string ansi = Write(Path.Combine("A", "K1-ANSI.xml"), XML.Replace("</Device>", "<CustomData><DeviceImage>../K1.png</DeviceImage></CustomData></Device>"));
        string iso = Write(Path.Combine("B", "K1-ISO.xml"), XML.Replace("</Device>", "<CustomData><DeviceImage>ISO.png</DeviceImage></CustomData></Device>"));

        // Merged even from different directories, every image is relative to its own file
        await CallText("convert", ("files", new[] { ansi, iso }), ("output", _root));
        DeviceLayout layout = DeviceLayoutSerializer.Load(Path.Combine(_root, "K1.json"));
        Assert.AreEqual("K1.png", layout.Image);
        Assert.AreEqual("B/ISO.png", layout.Variants[KeyboardLayoutType.ISO].Image);
    }

    [TestMethod]
    public async Task ConvertKleTest()
    {
        string text = await CallText("convert", ("from", "kle"), ("text", """["Esc", "?!"]"""), ("model", "K1"), ("map", new Dictionary<string, string> { ["?!"] = "Keyboard_Function" }));
        Assert.StartsWith("text -> K1.json:\n", text);

        DeviceLayout layout = DeviceLayoutSerializer.Load(new MemoryStream(Encoding.UTF8.GetBytes(text["text -> K1.json:\n".Length..])));
        CollectionAssert.AreEqual(new[] { nameof(LedId.Keyboard_Escape), nameof(LedId.Keyboard_Function) }, layout.Leds.Select(x => x.Id.ToString()).ToArray());

        // Not over the KLE file itself
        string kle = Write("K2.json", """["Esc"]""");
        StringAssert.EndsWith(await CallError("convert", ("from", "kle"), ("files", new[] { kle }), ("output", _root)), "The layout would overwrite the KLE file. Use another output or model.");
        Assert.StartsWith($"{kle} -> {Path.Combine(_root, "K3.json")}", await CallText("convert", ("from", "kle"), ("files", new[] { kle }), ("output", _root), ("model", "K3")));
    }

    [TestMethod]
    public async Task GuideTest()
    {
        LayoutGuide.TryGetTopic("skill", out string skill);
        Assert.AreEqual(skill.ReplaceLineEndings("\n"), await CallText("guide"));
        StringAssert.StartsWith(await CallError("guide", ("topic", "nope")), "'nope' is not a topic.");
    }

    #endregion
}
