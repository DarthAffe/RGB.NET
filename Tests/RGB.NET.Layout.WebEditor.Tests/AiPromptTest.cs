using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Tests;

[TestClass]
public class AiPromptTest
{
    #region Constants

    private const string MOUSE = """
                                 { "format": 2, "type": "Mouse", "w": 60, "h": 120, "leds": [
                                   { "id": "Mouse1", "x": 70, "y": 0, "w": 10, "h": 10 }
                                 ] }
                                 """;

    #endregion

    #region Tests

    [TestMethod]
    public void NewTest()
    {
        string prompt = AiPrompt.Create(null, null);

        Assert.Contains("Create the layout of the device I describe or show you.", prompt);
        Assert.DoesNotContain("## The layout\n", prompt);

        // Every reference, the kind of device is not known yet
        Assert.Contains("### Single LED", prompt);
        Assert.Contains("### Units and rows", prompt);
        Assert.Contains("### Measuring", prompt);

        // The topics of the guide are sections of the prompt
        Assert.DoesNotContain("\n# ", prompt);
        Assert.Contains("\n## The layout format\n", prompt);
        Assert.Contains("\n### Lengths\n", prompt);
    }

    [TestMethod]
    public void LayoutTest()
    {
        LayoutDocument document = new("Mouse", LayoutOrigin.Json, MOUSE, null, null, [], new ImageLibrary());
        string prompt = AiPrompt.Create(document, " Move the LED into the mouse. ");

        Assert.Contains("## Task\nMove the LED into the mouse.\n", prompt);
        Assert.Contains("A Mouse layout.", prompt);
        Assert.Contains(MOUSE, prompt);

        // The problems with their line, and the reference for mice only
        Assert.Contains("## Problems the editor found\n- Line 2: warning: ", prompt);
        Assert.Contains("### Measuring", prompt);
        Assert.DoesNotContain("### Units and rows", prompt);
    }

    [TestMethod]
    public void WithoutGuideTest()
    {
        LayoutDocument document = new("Mouse", LayoutOrigin.Json, MOUSE, null, null, [], new ImageLibrary());
        string prompt = AiPrompt.Create(document, null, false);

        // The chat knows the format from the skill
        Assert.Contains("The rgbnet-layout skill describes the format", prompt);
        Assert.Contains(MOUSE, prompt);
        Assert.DoesNotContain("## The layout format\n", prompt);
        Assert.DoesNotContain("### Measuring", prompt);
    }

    [TestMethod]
    public void ExtractTest()
    {
        // The last code block with a layout
        string answer = """
                        Here is the changed part:

                        ```json
                        "leds": []
                        ```

                        And the whole layout:

                        ```jsonc
                        // Mouse
                        { "format": 2 }
                        ```

                        I assumed the size from the photo.
                        """;
        Assert.AreEqual("// Mouse\n{ \"format\": 2 }\n", AiPrompt.ExtractLayout(answer).ReplaceLineEndings("\n"));

        Assert.AreEqual("{ \"format\": 2 }\n", AiPrompt.ExtractLayout("  { \"format\": 2 }  "));
        Assert.IsNull(AiPrompt.ExtractLayout("I need a photo of the device."));
        Assert.IsNull(AiPrompt.ExtractLayout("```\nno layout\n```"));
    }

    #endregion
}
