using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Layout.Authoring;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Tests;

[TestClass]
public class EditorSessionTest
{
    #region Constants

    private const string JSON = """
                                // My keyboard
                                { "format": 2, "name": "K1", "type": "Keyboard", "model": "K1 Pro", "w": 100, "h": 50, "leds": [
                                  { "row": { "x": 0, "y": 0 }, "leds": [ "Keyboard_A", "Keyboard_B" ] }
                                ] }
                                """;

    private static readonly byte[] PNG = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0];

    #endregion

    #region Helper

    private static EditorFile File(string name, string text) => new(name, Encoding.UTF8.GetBytes(text));

    private static string Xml(string leds, string model = "K95")
        => $"""
            <Device>
              <Name>Test</Name>
              <Type>Keyboard</Type>
              <Model>{model}</Model>
              <Width>100</Width>
              <Height>50</Height>
              <Leds>{leds}</Leds>
            </Device>
            """;

    #endregion

    #region Tests

    [TestMethod]
    public async Task OpenJsonTest()
    {
        EditorSession session = new(new FakeUrls());
        ImmutableArray<string> messages = await session.OpenAsync([File("Layouts/K1.json", JSON)]);

        Assert.IsEmpty(messages);
        LayoutDocument document = session.Documents.Single();
        Assert.AreSame(document, session.Active);
        Assert.AreEqual("K1", document.Name);
        Assert.AreEqual(LayoutOrigin.Json, document.Origin);
        Assert.IsNull(document.Note);

        // The text stays as it is, with its comments, and is downloaded under its own name
        Assert.AreEqual(JSON, document.Text);
        Assert.AreEqual("K1.json", document.FileName);
        Assert.HasCount(2, document.Layout!.Leds);
        Assert.HasCount(2, document.Scene!.Leds);
        Assert.IsEmpty(document.Problems);
        Assert.IsFalse(document.IsModified);
    }

    [TestMethod]
    public async Task OpenXmlTest()
    {
        EditorSession session = new(new FakeUrls());
        ImmutableArray<string> messages = await session.OpenAsync([
            File("K95-ANSI.xml", Xml("""<Led Id="Keyboard_A"><X>0</X><Y>0</Y></Led><Led Id="Keyboard_Enter"><Width>2</Width></Led>""")),
            File("K95-ISO.xml", Xml("""<Led Id="Keyboard_A"><X>0</X><Y>0</Y></Led><Led Id="Keyboard_Enter"><Width>1.5</Width><Height>2</Height></Led>"""))
        ]);

        // The files of one device are one layout with variants
        Assert.IsEmpty(messages);
        LayoutDocument document = session.Documents.Single();
        Assert.AreEqual("K95", document.Name);
        Assert.AreEqual(LayoutOrigin.Xml, document.Origin);
        Assert.AreEqual("K95.json", document.FileName);
        Assert.AreEqual("Converted from the XML layouts 'K95-ANSI', 'K95-ISO'.", document.Note);
        CollectionAssert.AreEqual(new[] { KeyboardLayoutType.Unknown, KeyboardLayoutType.ISO }, document.Variants.ToArray());
        Assert.StartsWith("{", document.Text);
        Assert.IsTrue(document.IsModified);

        Assert.AreEqual(38, document.View!.Leds.Single(x => x.Id == "Keyboard_Enter").Width);
        document.Variant = KeyboardLayoutType.ISO;
        Assert.AreEqual(28.5f, document.View!.Leds.Single(x => x.Id == "Keyboard_Enter").Width);
    }

    [TestMethod]
    public async Task OpenKleTest()
    {
        EditorSession session = new(new FakeUrls());
        await session.OpenAsync([File("board.json", """["Esc", "Q", "Zz"]""")]);

        LayoutDocument document = session.Documents.Single();
        Assert.AreEqual(LayoutOrigin.Kle, document.Origin);
        Assert.AreEqual("board", document.Name);
        Assert.AreEqual("board.json", document.FileName);
        CollectionAssert.AreEqual(new[] { "Keyboard_Escape", "Keyboard_Q", "Keyboard_Custom1" }, document.Layout!.Leds.Select(x => x.Id).ToArray());

        // What the import did not understand is kept apart from the problems of the JSON
        Assert.IsTrue(document.ImportProblems.Single().Message.Contains("Zz", StringComparison.Ordinal));
        Assert.IsEmpty(document.Problems);
    }

    [TestMethod]
    public async Task OpenErrorsTest()
    {
        EditorSession session = new(new FakeUrls());
        ImmutableArray<string> messages = await session.OpenAsync([
            File("notes.txt", "Hello"),
            File("broken.xml", "<Device><Leds>"),
            File("broken.kle", "[\"Esc\""),
            File("broken.json", """{ "format": 2, "width": 10 }""")
        ]);

        Assert.HasCount(3, messages);
        Assert.AreEqual("notes.txt: error: The file is no layout, KLE keyboard or image.", messages[0]);
        Assert.StartsWith("broken.kle(", messages[1]);
        Assert.StartsWith("broken.xml", messages[2]);

        // A JSON layout with errors is opened, the problems tell what is wrong
        LayoutDocument document = session.Documents.Single();
        Assert.IsNull(document.Layout);
        Assert.IsNull(document.Scene);
        Assert.AreEqual(LayoutProblemSeverity.Error, document.Problems.Single().Severity);
    }

    [TestMethod]
    public async Task ImagesTest()
    {
        FakeUrls urls = new();
        EditorSession session = new(urls);
        await session.OpenAsync([File("K1.json", """
                                                 { "format": 2, "w": 100, "h": 50, "image": "Images\\Device.png", "images": { "DE": "Images/Device-DE.png" }, "leds": [
                                                   { "id": "Keyboard_A", "x": 0, "y": 0, "image": "Key.png" }
                                                 ] }
                                                 """)]);

        // Without opened images every image would be missing, so they are not checked
        LayoutDocument document = session.Active!;
        Assert.IsEmpty(document.Problems);
        CollectionAssert.AreEquivalent(new[] { "Key.png", "Images\\Device.png", "Images/Device-DE.png" }, document.MissingImages.ToArray());
        Assert.IsNull(document.Scene!.ImageUrl);

        await session.OpenAsync([new EditorFile("device.PNG", PNG)]);
        Assert.AreEqual("blob:1", document.Scene!.ImageUrl);
        Assert.IsNull(document.Scene.Leds.Single().ImageUrl);
        CollectionAssert.AreEquivalent(new[] { "Key.png", "Images/Device-DE.png" }, document.MissingImages.ToArray());
        Assert.HasCount(2, document.Problems.Where(x => x.Kind == LayoutProblemKind.MissingImage).ToArray());

        // Images of a key show those images, the others keep the default
        CollectionAssert.AreEqual(new[] { "DE" }, document.ImageSets.ToArray());
        document.ImageSet = "DE";
        Assert.IsNull(document.Scene!.ImageUrl);
        document.ImageSet = "FR";
        Assert.IsNull(document.ImageSet);

        // An image with the same name replaces the old one
        await session.OpenAsync([new EditorFile("Device.png", PNG)]);
        Assert.AreEqual("blob:2", document.Scene!.ImageUrl);
        CollectionAssert.AreEqual(new[] { "blob:1" }, urls.Revoked);
    }

    [TestMethod]
    public async Task OpenWithImagesTest()
    {
        EditorSession session = new(new FakeUrls());
        await session.OpenAsync([File("K1.json", """{ "format": 2, "w": 100, "h": 50, "image": "Device.png", "leds": [] }"""), new EditorFile("Device.png", PNG)]);

        // Images are opened first, so the layout opened with them finds them
        Assert.AreEqual("blob:1", session.Active!.Scene!.ImageUrl);
        Assert.IsEmpty(session.Active.Problems);
    }

    [TestMethod]
    public void PasteTest()
    {
        EditorSession session = new(new FakeUrls());

        Assert.IsEmpty(session.Paste(JSON));
        LayoutDocument document = session.Active!;
        Assert.AreEqual("Pasted", document.Name);
        Assert.AreEqual(LayoutOrigin.Json, document.Origin);

        Assert.IsTrue(document.IsModified);

        // Without a file the model names the file
        Assert.AreEqual("K1 Pro.json", document.FileName);

        Assert.IsEmpty(session.Paste("""["Esc"]"""));
        Assert.AreEqual(LayoutOrigin.Kle, session.Active!.Origin);
        Assert.AreEqual("Pasted.json", session.Active.FileName);

        Assert.IsEmpty(session.Paste(Xml("""<Led Id="Keyboard_A"><X>0</X><Y>0</Y></Led>""")));
        Assert.AreEqual(LayoutOrigin.Xml, session.Active!.Origin);

        CollectionAssert.AreEqual(new[] { "The pasted text is no layout or KLE keyboard." }, session.Paste("Hello").ToArray());
        Assert.HasCount(3, session.Documents);
    }

    [TestMethod]
    public void NewTest()
    {
        EditorSession session = new(new FakeUrls());
        Assert.IsTrue(LayoutPresets.TryGet("keyboard", out LayoutPreset preset));

        LayoutDocument document = session.New(preset, "Vendor", " K1/Pro ");
        Assert.AreSame(document, session.Active);
        Assert.AreEqual(LayoutOrigin.Preset, document.Origin);
        Assert.AreEqual("K1/Pro", document.Name);
        Assert.AreEqual("K1-Pro.json", document.FileName);
        Assert.AreEqual("Vendor", document.Layout!.Vendor);
        Assert.Contains(KeyboardLayoutType.ISO, document.Variants);
        Assert.IsEmpty(document.Problems);

        // There is no file of it until it is downloaded
        Assert.IsTrue(document.IsModified);
        document.MarkAsSaved();
        Assert.IsFalse(document.IsModified);

        // The comments of the preset stay
        Assert.StartsWith("//", document.Text);

        Assert.AreEqual("keyboard", session.New(preset).Name);
    }

    [TestMethod]
    public void CloseTest()
    {
        EditorSession session = new(new FakeUrls());
        session.Paste(JSON);
        session.Paste(JSON);
        session.Paste(JSON);
        LayoutDocument first = session.Documents[0], second = session.Documents[1], third = session.Documents[2];

        session.Activate(second);
        session.Close(second);
        Assert.AreSame(third, session.Active);

        session.Close(first);
        Assert.AreSame(third, session.Active);

        session.Close(third);
        Assert.IsNull(session.Active);
        Assert.IsEmpty(session.Documents);

        Assert.ThrowsExactly<ArgumentException>(() => session.Activate(first));
    }

    [TestMethod]
    public void SelectProblemTest()
    {
        EditorSession session = new(new FakeUrls());
        session.Paste("""
                      { "format": 2, "w": 100, "h": 50, "leds": [
                        { "id": "Keyboard_A", "x": 0, "y": 0, "w": 0 },
                        { "id": "Keyboard_B", "x": 20, "y": 0 }
                      ],
                      "variants": { "ISO": { "leds": [ { "id": "Keyboard_A", "x": 0, "y": 0 }, { "id": "Keyboard_C", "x": 200, "y": 0 } ] } } }
                      """);
        LayoutDocument document = session.Active!;

        // The problem of a variant shows the variant
        LayoutProblem outside = document.Problems.Single(x => x.Kind == LayoutProblemKind.OutsideDevice);
        document.Select(outside);
        Assert.AreEqual(KeyboardLayoutType.ISO, document.Variant);
        CollectionAssert.AreEqual(new[] { "Keyboard_C" }, document.SelectedLeds.ToArray());
        Assert.AreEqual(200, document.Selection.Single().X);
        Assert.Contains("Keyboard_C", document.Scene!.Leds.Where(x => x.IsMarked).Select(x => x.Id).ToArray());

        // The variant replaces the LED of a problem of the base, so the base is shown
        document.Select(document.Problems.Single(x => x.Kind == LayoutProblemKind.NoSize));
        Assert.AreEqual(KeyboardLayoutType.Unknown, document.Variant);
        Assert.AreEqual("keyboard_a", document.Selection.Single().Id.ToLowerInvariant());

        // Variants the layout does not have show the base
        document.Variant = KeyboardLayoutType.JIS;
        Assert.AreEqual(KeyboardLayoutType.Unknown, document.Variant);

        document.Select(["Keyboard_C"]);
        Assert.IsEmpty(document.Selection);
    }

    #endregion

    private sealed class FakeUrls : IObjectUrls
    {
        #region Properties & Fields

        private int _count;

        public List<string> Revoked { get; } = [];

        #endregion

        #region Methods

        public ValueTask<string> CreateAsync(ReadOnlyMemory<byte> content, string type)
        {
            Assert.AreEqual("image/png", type);
            return ValueTask.FromResult($"blob:{++_count}");
        }

        public ValueTask RevokeAsync(string url)
        {
            Revoked.Add(url);
            return ValueTask.CompletedTask;
        }

        #endregion
    }
}
