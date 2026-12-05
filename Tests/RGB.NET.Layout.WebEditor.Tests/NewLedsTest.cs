using System.Collections.Immutable;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Tests;

[TestClass]
public class NewLedsTest
{
    #region Constants

    private const float UNIT = 19.05f;
    private const float TOLERANCE = 0.0001f;

    private static readonly Size UNIT_SIZE = new(UNIT, UNIT);

    #endregion

    #region Tests

    [TestMethod]
    public void LedTest()
    {
        NewLeds leds = new() { Kind = NewLedsKind.Led, Ids = " Keyboard_Escape ", X = "0.25u", Y = "5", Width = "1.5u", Shape = Shape.Circle };

        Assert.AreEqual("""{"id":"Keyboard_Escape","x":"0.25u","y":5,"w":"1.5u","h":"1u","shape":"Circle"}""", leds.ToJson(out string error));
        Assert.IsNull(error);

        LedLayout led = leds.Create(UNIT_SIZE, out error).Single();
        Assert.IsNull(error);
        Assert.AreEqual(Snapping.Units(0.25, UNIT), led.X);
        Assert.AreEqual(5, led.Y);
        Assert.AreEqual(Snapping.Units(1.5, UNIT), led.Width);
        Assert.AreEqual(Shape.Circle, led.Shape);
    }

    [TestMethod]
    public void RowTest()
    {
        // Counted up from the first id
        NewLeds leds = new() { Kind = NewLedsKind.Row, Ids = "LedStripe1", Count = 3, Width = "5", Height = "5", Gap = "1" };
        ImmutableArray<LedLayout> created = leds.Create(UNIT_SIZE, out string error);
        Assert.IsNull(error);
        CollectionAssert.AreEqual(new[] { "LedStripe1", "LedStripe2", "LedStripe3" }, created.Select(x => x.Id).ToArray());
        CollectionAssert.AreEqual(new[] { 0f, 6f, 12f }, created.Select(x => x.X).ToArray());

        // Or listed
        leds = new NewLeds { Kind = NewLedsKind.Column, Ids = "Keyboard_Q, Keyboard_W;Keyboard_E", X = "1u" };
        created = leds.Create(UNIT_SIZE, out error);
        Assert.IsNull(error);
        CollectionAssert.AreEqual(new[] { "Keyboard_Q", "Keyboard_W", "Keyboard_E" }, created.Select(x => x.Id).ToArray());
        CollectionAssert.AreEqual(new[] { 0f, UNIT, 2 * UNIT }, created.Select(x => x.Y).ToArray());
        Assert.IsTrue(created.All(x => x.X == UNIT));

        // One LED of a row is no first id
        leds = new NewLeds { Kind = NewLedsKind.Row, Ids = "Keyboard_A", Count = 1 };
        Assert.AreEqual("Keyboard_A", leds.Create(UNIT_SIZE, out error).Single().Id);
    }

    [TestMethod]
    public void GridTest()
    {
        NewLeds leds = new() { Kind = NewLedsKind.Grid, Ids = "LedMatrix1", Columns = 3, Rows = 2, Pitch = "10", Width = "8", Height = "8", Order = "SnakeRows" };
        ImmutableArray<LedLayout> created = leds.Create(UNIT_SIZE, out string error);

        Assert.IsNull(error);
        Assert.HasCount(6, created);
        Assert.AreEqual(10, created[1].X);

        // The second row goes back
        Assert.AreEqual(20, created[3].X);
        Assert.AreEqual(10, created[3].Y);
    }

    [TestMethod]
    public void RingTest()
    {
        NewLeds leds = new() { Kind = NewLedsKind.Ring, Ids = "Fan1", Count = 4, X = "50", Y = "50", Radius = "10", Width = "4", Height = "4", IsCounterclockwise = true };
        ImmutableArray<LedLayout> created = leds.Create(UNIT_SIZE, out string error);

        Assert.IsNull(error);
        Assert.HasCount(4, created);

        // The first at the top, the second at the left, centered on their points
        Assert.AreEqual(48, created[0].X, TOLERANCE);
        Assert.AreEqual(38, created[0].Y, TOLERANCE);
        Assert.AreEqual(38, created[1].X, TOLERANCE);
        Assert.AreEqual(48, created[1].Y, TOLERANCE);
    }

    [TestMethod]
    public void ErrorTest()
    {
        Assert.IsEmpty(new NewLeds { Ids = " " }.Create(UNIT_SIZE, out string error));
        Assert.AreEqual("Enter the id of the LED.", error);

        new NewLeds { Kind = NewLedsKind.Led, Ids = "Keyboard_A Keyboard_B" }.Create(UNIT_SIZE, out error);
        Assert.AreEqual("One LED has one id, add a row to add more.", error);

        new NewLeds { Ids = "Keyboard_A", X = "abc" }.Create(UNIT_SIZE, out error);
        Assert.AreEqual("'x' has to be a length in mm, like 12.5, or in units, like 1.5u.", error);

        new NewLeds { Ids = "Keyboard_A", Width = "" }.Create(UNIT_SIZE, out error);
        Assert.AreEqual("The width has to be a length in mm, like 12.5, or in units, like 1.5u.", error);

        new NewLeds { Kind = NewLedsKind.Grid, Ids = "LedMatrix1", Columns = 0 }.Create(UNIT_SIZE, out error);
        Assert.AreEqual("A grid needs at least 1 column and 1 row.", error);

        new NewLeds { Ids = "LedStripe1", Count = 0 }.Create(UNIT_SIZE, out error);
        Assert.AreEqual("The number of LEDs has to be at least 1.", error);

        // The layout tells what is wrong
        Assert.IsEmpty(new NewLeds { Ids = "Keyboard_A", Count = 3 }.Create(UNIT_SIZE, out error));
        Assert.IsNotNull(error);
    }

    [TestMethod]
    public void PreviewTest()
    {
        // Placed before an id is entered, the ids stay empty
        NewLeds leds = new() { Kind = NewLedsKind.Grid, Columns = 3, Rows = 2, X = "10", Y = "20", Width = "5", Height = "5" };
        ImmutableArray<LedLayout> preview = leds.CreatePreview(UNIT_SIZE);
        Assert.HasCount(6, preview);
        Assert.AreEqual(10, preview[0].X, TOLERANCE);
        Assert.AreEqual(20, preview[0].Y, TOLERANCE);
        Assert.AreEqual("", leds.Ids);

        // With ids like they are added
        leds.Ids = "LedMatrix1";
        Assert.AreEqual("LedMatrix6", leds.CreatePreview(UNIT_SIZE)[5].Id);

        // Nothing while something cannot be placed
        leds.X = "abc";
        Assert.IsEmpty(leds.CreatePreview(UNIT_SIZE));
    }

    #endregion
}
