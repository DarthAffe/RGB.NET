using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Layout.Authoring;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Tests;

[TestClass]
public class LayoutDocumentTest
{
    #region Constants

    private const float UNIT = 19.05f;

    private const string JSON = """
                                // My keyboard
                                { "format": 2, "w": 100, "h": 50, "leds": [
                                  { "row": { "x": 0, "y": 0 }, "leds": [ "Keyboard_A", "Keyboard_B" ] }
                                ],
                                "variants": { "ISO": { "leds": [ { "id": "Keyboard_C", "x": 0, "y": "1u" } ] } } }
                                """;

    #endregion

    #region Helper

    private static LayoutDocument Open(string json = JSON) => new("Test", LayoutOrigin.Json, json, "Test.json", null, [], new ImageLibrary());

    private static LedLayout Led(LayoutDocument document, string id) => document.View!.Leds.Single(x => x.Id == id);

    #endregion

    #region Tests

    [TestMethod]
    public void SelectTest()
    {
        LayoutDocument document = Open();

        document.Select(["Keyboard_B", "keyboard_b", "Keyboard_A"]);
        CollectionAssert.AreEqual(new[] { "Keyboard_B", "Keyboard_A" }, document.SelectedLeds.ToArray());

        // In the order of the layout
        CollectionAssert.AreEqual(new[] { "Keyboard_A", "Keyboard_B" }, document.Selection.Select(x => x.Id).ToArray());

        document.ToggleSelection("keyboard_a");
        CollectionAssert.AreEqual(new[] { "Keyboard_B" }, document.SelectedLeds.ToArray());
        document.ToggleSelection("Keyboard_C");
        document.AddToSelection(["Keyboard_A"]);
        CollectionAssert.AreEqual(new[] { "Keyboard_B", "Keyboard_C", "Keyboard_A" }, document.SelectedLeds.ToArray());

        // The layout itself has no C
        Assert.HasCount(2, document.Selection);

        document.Variant = KeyboardLayoutType.ISO;
        document.SelectAll();
        CollectionAssert.AreEqual(new[] { "Keyboard_A", "Keyboard_B", "Keyboard_C" }, document.SelectedLeds.ToArray());
    }

    [TestMethod]
    public void MoveUndoTest()
    {
        LayoutDocument document = Open();
        Assert.IsTrue(document.CanEdit);
        Assert.IsFalse(document.IsModified);

        document.Select(["Keyboard_B"]);
        Assert.IsNull(document.Move(Snapping.Units(0.25, UNIT), 0));

        // The text is written anew, the row is kept with a gap in units
        Assert.AreEqual(Snapping.Units(1.25, UNIT), Led(document, "Keyboard_B").X);
        Assert.Contains("\"gap\": \"0.25u\"", document.Text);
        Assert.DoesNotContain("// My keyboard", document.Text);
        Assert.IsTrue(document.IsModified);
        Assert.IsTrue(document.IsRewritten);
        Assert.IsTrue(document.CanUndo);

        // Back to the opened text, with its comment
        document.Undo();
        Assert.AreEqual(JSON, document.Text);
        Assert.IsFalse(document.IsModified);
        Assert.IsFalse(document.IsRewritten);
        Assert.IsTrue(document.CanRedo);

        document.Redo();
        Assert.AreEqual(Snapping.Units(1.25, UNIT), Led(document, "Keyboard_B").X);
        Assert.IsFalse(document.CanRedo);

        // The selection stays
        CollectionAssert.AreEqual(new[] { "Keyboard_B" }, document.SelectedLeds.ToArray());
    }

    [TestMethod]
    public void StepsTest()
    {
        LayoutDocument document = Open();
        document.Select(["Keyboard_A"]);

        // Steps of one move are undone as one
        document.Move(0, 1, true);
        document.Move(0, 1, true);
        document.Move(0, 1, true);
        Assert.AreEqual(3, Led(document, "Keyboard_A").Y);

        document.Move(1, 0);
        document.Undo();
        Assert.AreEqual(0, Led(document, "Keyboard_A").X);
        Assert.AreEqual(3, Led(document, "Keyboard_A").Y);

        document.Undo();
        Assert.AreEqual(0, Led(document, "Keyboard_A").Y);
        Assert.IsFalse(document.CanUndo);

        // A move of other LEDs is a change of its own
        document.Move(0, 1, true);
        document.Select(["Keyboard_B"]);
        document.Move(0, 1, true);
        document.Undo();
        Assert.AreEqual(1, Led(document, "Keyboard_A").Y);
        Assert.AreEqual(0, Led(document, "Keyboard_B").Y);
    }

    [TestMethod]
    public void VariantStepsTest()
    {
        LayoutDocument document = Open();
        document.Select(["Keyboard_A"]);
        document.Move(0, 1, true);

        // A move of the same LED in a variant is a change of its own
        document.Variant = KeyboardLayoutType.ISO;
        document.Move(0, 1, true);
        Assert.AreEqual(2, Led(document, "Keyboard_A").Y);

        document.Undo();
        Assert.AreEqual(1, Led(document, "Keyboard_A").Y);
    }

    [TestMethod]
    public void IsModifiedTest()
    {
        LayoutDocument document = Open();
        document.Select(["Keyboard_A"]);
        document.Move(1, 0);
        Assert.IsTrue(document.IsModified);

        // The downloaded text is the saved one, not the opened one
        document.MarkAsSaved();
        Assert.IsFalse(document.IsModified);
        document.Undo();
        Assert.IsTrue(document.IsModified);
        document.Redo();
        Assert.IsFalse(document.IsModified);
    }

    [TestMethod]
    public void ShowSelectionTest()
    {
        const string ERRORS = """{ "format": 2, "w": 100, "h": 50, "leds": [ { "id": "Keyboard_A", "x": 0, "y": 0 }, { "id": "Keyboard_B", "x": 80, "y": 0, "w": 0 } ] }""";
        LayoutDocument document = Open(ERRORS);
        document.Viewport.Resize(100, 100);
        document.Viewport.Fit(new Rectangle(0, 0, 20, 20));
        double left = document.Viewport.Left;

        // Selected in the view, it stays where it is
        document.Select(["Keyboard_B"]);
        Assert.AreEqual(left, document.Viewport.Left);

        document.Select(document.Problems.Single(x => x.Led == "Keyboard_B"));
        Assert.IsGreaterThan(left, document.Viewport.Left);
    }

    [TestMethod]
    public void WrittenTextTest()
    {
        // A text written like the editor writes it loses nothing
        LayoutDocument written = Open();
        written.Select(["Keyboard_A"]);
        written.Move(1, 0);
        LayoutDocument document = Open(written.Text);

        document.Select(["Keyboard_A"]);
        document.Move(1, 0);
        Assert.IsTrue(document.IsModified);
        Assert.IsFalse(document.IsRewritten);

        // Neither do other line endings
        foreach (string lineEnding in new[] { "\n", "\r\n" })
        {
            document = Open(written.Text.ReplaceLineEndings(lineEnding));
            document.Select(["Keyboard_A"]);
            document.Move(1, 0);
            Assert.IsFalse(document.IsRewritten);
        }
    }

    [TestMethod]
    public void RenameTest()
    {
        LayoutDocument document = Open();

        document.Select(["Keyboard_A", "Keyboard_B"]);
        Assert.AreEqual("Select one LED to change its id.", document.Rename("Keyboard_Q"));

        document.Select(["Keyboard_A"]);
        Assert.AreEqual("There already is a LED 'Keyboard_B'.", document.Rename("keyboard_b"));

        // The ids of every variant are taken
        Assert.AreEqual("There already is a LED 'Keyboard_C'.", document.Rename("Keyboard_C"));
        Assert.AreEqual("The id cannot be empty.", document.Rename(" "));
        Assert.IsFalse(document.CanUndo);

        Assert.IsNull(document.Rename(" Keyboard_Q "));
        CollectionAssert.AreEqual(new[] { "Keyboard_Q", "Keyboard_B" }, document.View!.Leds.Select(x => x.Id).ToArray());
        CollectionAssert.AreEqual(new[] { "Keyboard_Q" }, document.SelectedLeds.ToArray());
    }

    [TestMethod]
    public void AddDeleteTest()
    {
        LayoutDocument document = Open();

        Assert.AreEqual("There already is a LED 'Keyboard_A'.", document.Add([new LedLayout { Id = "Keyboard_A", Width = 1, Height = 1 }]));
        Assert.IsFalse(document.CanUndo);

        Assert.IsNull(document.Add([new LedLayout { Id = "Keyboard_D", X = 50, Width = 10, Height = 10 }, new LedLayout { Id = "Keyboard_E", X = 60, Width = 10, Height = 10 }]));
        CollectionAssert.AreEqual(new[] { "Keyboard_D", "Keyboard_E" }, document.SelectedLeds.ToArray());
        Assert.HasCount(4, document.View!.Leds);

        Assert.IsNull(document.Delete());
        Assert.IsEmpty(document.SelectedLeds);
        Assert.HasCount(2, document.View!.Leds);

        // In a variant they are added to the variant
        document.Variant = KeyboardLayoutType.ISO;
        Assert.IsNull(document.Add([new LedLayout { Id = "Keyboard_D", X = 50, Width = 10, Height = 10 }]));
        Assert.HasCount(2, document.Layout!.Variants[KeyboardLayoutType.ISO].Leds);
        Assert.HasCount(2, document.Layout.Leds);
    }

    [TestMethod]
    public void VariantTest()
    {
        LayoutDocument document = Open();
        document.Variant = KeyboardLayoutType.ISO;
        document.Select(["Keyboard_A"]);
        Assert.AreEqual(LedSource.Base, document.GetSource("Keyboard_A"));

        // A LED of the layout is moved for every variant
        document.Move(0, 5);
        Assert.AreEqual(5, document.Layout!.Leds.Single(x => x.Id == "Keyboard_A").Y);

        // An own one only for the variant
        Assert.IsNull(document.ReplaceInVariant());
        Assert.AreEqual(LedSource.Replaced, document.GetSource("Keyboard_A"));
        document.Move(0, 5);
        Assert.AreEqual(5, document.Layout!.Leds.Single(x => x.Id == "Keyboard_A").Y);
        Assert.AreEqual(10, Led(document, "Keyboard_A").Y);

        Assert.IsNull(document.RestoreFromBase());
        Assert.AreEqual(5, Led(document, "Keyboard_A").Y);

        // Removed from the variant, the layout keeps it
        Assert.IsNull(document.Delete());
        Assert.DoesNotContain("Keyboard_A", document.View!.Leds.Select(x => x.Id).ToArray());
        Assert.HasCount(2, document.Layout!.Leds);
    }

    [TestMethod]
    public void ErrorTest()
    {
        LayoutDocument document = Open();
        document.Select(["Keyboard_A"]);

        // What cannot be written is not changed
        string error = document.ChangeSelection(x => x with { Width = -1 });
        Assert.AreEqual("The width of the LED 'Keyboard_A' has to be a finite number and cannot be negative.", error);
        Assert.AreEqual(JSON, document.Text);
        Assert.IsFalse(document.CanUndo);

        // A layout with errors cannot be changed
        LayoutDocument broken = Open("""{ "format": 2, "leds": [ { "id": "Keyboard_A" } ] }""");
        Assert.IsFalse(broken.CanEdit);
        Assert.IsNotNull(broken.ChangeDevice(x => x with { Name = "Test" }));
        Assert.IsNotNull(broken.Add([new LedLayout { Id = "Keyboard_B" }]));
        Assert.IsNull(broken.Delete());
    }

    [TestMethod]
    public void SetTextTest()
    {
        LayoutDocument document = Open();
        LayoutScene scene = document.Scene!;

        // Typing is undone as one, the view keeps the layout before the errors
        document.SetText(JSON.Replace("\"w\": 100", "\"w\": 1"), true);
        document.SetText(JSON.Replace("\"w\": 100", "\"w\": "), true);
        Assert.IsNull(document.Layout);
        Assert.IsNull(document.Scene);
        Assert.AreSame(scene, document.LastScene);
        Assert.IsTrue(document.Problems.Any(x => x.Severity == LayoutProblemSeverity.Error));

        document.SetText(JSON.Replace("\"w\": 100", "\"w\": 120"), true);
        Assert.AreEqual(120, document.Layout!.Width);
        Assert.AreNotSame(scene, document.LastScene);
        Assert.IsFalse(document.IsRewritten);

        document.Undo();
        Assert.AreEqual(JSON, document.Text);
        Assert.IsFalse(document.CanUndo);

        // The shown variant and images are kept while the typed text has errors
        const string IMAGES = """{ "format": 2, "w": 100, "h": 50, "images": { "DE": "de.png" }, "leds": [], "variants": { "ISO": { "leds": [ { "id": "Keyboard_C", "x": 0, "y": 0 } ] } } }""";
        document = Open(IMAGES);
        document.Variant = KeyboardLayoutType.ISO;
        document.ImageSet = "DE";
        document.SetText(IMAGES[..^1], true);
        Assert.IsNull(document.Layout);
        document.SetText(IMAGES, true);
        Assert.AreEqual(KeyboardLayoutType.ISO, document.Variant);
        Assert.AreEqual("DE", document.ImageSet);

        // They are gone if the text does not have them anymore
        document.SetText("""{ "format": 2, "w": 100, "h": 50, "leds": [] }""", true);
        Assert.AreEqual(KeyboardLayoutType.Unknown, document.Variant);
        Assert.IsNull(document.ImageSet);

        // A text that is not typed is a change of its own
        document = Open();
        document.SetText(JSON.Replace("\"w\": 100", "\"w\": 110"));
        document.SetText(JSON.Replace("\"w\": 100", "\"w\": 120"));
        document.Undo();
        Assert.AreEqual(110, document.Layout!.Width);
    }

    [TestMethod]
    public void RewrittenTest()
    {
        // A text like the editor writes it
        LayoutDocument written = Open();
        written.Select(["Keyboard_A"]);
        written.Move(1, 0);
        LayoutDocument document = Open(written.Text);
        document.Select(["Keyboard_A"]);

        document.Move(1, 0);
        document.SetText("// Typed\n" + document.Text, true);
        Assert.IsFalse(document.IsRewritten);
        Assert.AreEqual(0, document.RewriteCount);

        // The typed comment is lost by the next move, undo gets it back
        document.Move(1, 0);
        Assert.IsTrue(document.IsRewritten);
        Assert.AreEqual(1, document.RewriteCount);
        Assert.DoesNotContain("// Typed", document.Text);

        document.Undo();
        Assert.IsFalse(document.IsRewritten);
        Assert.Contains("// Typed", document.Text);

        document.Redo();
        Assert.IsTrue(document.IsRewritten);
        Assert.AreEqual(1, document.RewriteCount);

        // It stays lost while typing
        document.SetText(document.Text + " ", true);
        Assert.IsTrue(document.IsRewritten);

        // Only a change that loses something counts, the notice comes back for it
        document.Move(1, 0);
        Assert.AreEqual(2, document.RewriteCount);
        document.Move(1, 0);
        Assert.AreEqual(2, document.RewriteCount);
    }

    #endregion
}
