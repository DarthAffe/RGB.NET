using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Tests;

[TestClass]
public class AiAnswerTest
{
    #region Constants

    private const string BEFORE = """
                                  { "format": 2, "type": "Keyboard", "w": 100, "h": 30, "leds": [
                                    { "id": "Keyboard_A", "x": 0, "y": 0 },
                                    { "id": "Keyboard_B", "x": 20, "y": 0 },
                                    { "id": "Keyboard_C", "x": 40, "y": 0 }
                                  ] }
                                  """;

    private const string ANSWER = """
                                  Here is the fixed layout:

                                  ```jsonc
                                  { "format": 2, "type": "Keyboard", "w": 100, "h": 30, "leds": [
                                    { "id": "Keyboard_A", "x": 0, "y": 0 },
                                    { "id": "Keyboard_B", "x": 21, "y": 0 },
                                    { "id": "Keyboard_D", "x": 60, "y": 0 },
                                    { "id": "Keyboard_E", "x": 61, "y": 0 }
                                  ] }
                                  ```

                                  I moved B by 1 mm.
                                  """;

    #endregion

    #region Tests

    [TestMethod]
    public void CompareTest()
    {
        LayoutDocument document = new("Keyboard", LayoutOrigin.Json, BEFORE, null, null, [], new ImageLibrary());
        AiAnswer answer = AiAnswer.Read(ANSWER, document.Layout);

        Assert.IsNotNull(answer);
        Assert.IsNotNull(answer.Layout);
        Assert.StartsWith("{ \"format\": 2", answer.Text);
        Assert.AreEqual(4, answer.Leds);

        // D and E overlap
        Assert.AreEqual(0, answer.Errors);
        Assert.IsGreaterThan(0, answer.Warnings);

        Assert.IsTrue(answer.IsCompared);
        Assert.AreEqual(2, answer.Added);
        Assert.AreEqual(1, answer.Changed);
        Assert.AreEqual(1, answer.Removed);
    }

    [TestMethod]
    public void NewTest()
    {
        AiAnswer answer = AiAnswer.Read(ANSWER, null);

        Assert.IsNotNull(answer);
        Assert.IsFalse(answer.IsCompared);
        Assert.AreEqual(0, answer.Added);
    }

    [TestMethod]
    public void ErrorTest()
    {
        Assert.IsNull(AiAnswer.Read("I need a photo of the device.", null));

        // Found, but it cannot be loaded
        AiAnswer answer = AiAnswer.Read("```jsonc\n{ \"format\": 2, \"leds\": [ { \"id\": \"Keyboard_A\", \"x\": } ] }\n```", null);
        Assert.IsNotNull(answer);
        Assert.IsNull(answer.Layout);
        Assert.AreEqual(0, answer.Leds);
        Assert.IsGreaterThan(0, answer.Errors);
    }

    #endregion
}
