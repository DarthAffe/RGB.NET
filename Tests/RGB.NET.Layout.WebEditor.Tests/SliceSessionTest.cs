using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Layout.Authoring.Shapes;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Tests;

[TestClass]
public class SliceSessionTest
{
    #region Constants

    private static readonly Size UNIT = new(19.05f, 19.05f);

    // A bar from 0,0 to 40,10 with an image, the ISO variant removes it and has its own one
    private const string JSON = """
                                { "format": 2, "leds": [
                                  { "id": "Mouse1", "x": 0, "y": 20, "w": 5, "h": 5 },
                                  { "id": "Mouse3", "x": 0, "y": 0, "w": 40, "h": 10, "image": "bar.png" },
                                  { "id": "Mouse2", "x": 10, "y": 20, "w": 5, "h": 5 }
                                ],
                                "variants": {
                                  "ISO": { "remove": [ "Mouse3" ] },
                                  "JIS": { "leds": [ { "id": "Mouse9", "x": 0, "y": 40, "w": 40, "h": 10 } ] }
                                } }
                                """;

    #endregion

    #region Helper

    private static LayoutDocument Open() => new("Test", LayoutOrigin.Json, JSON, null, null, [], new ImageLibrary());

    private static LedLayout Led(LayoutDocument document, string id) => document.View!.Leds.Single(x => x.Id == id);

    private static void Cut(SliceSession slice, double x1, double y1, double x2, double y2)
    {
        slice.StartDrag(null, x1, y1, UNIT, SnapMode.Millimeter, false);
        slice.UpdateDrag(x2, y2, false);
        slice.EndDrag(x2, y2, false);
    }

    #endregion

    #region Tests

    [TestMethod]
    public void TargetTest()
    {
        Assert.AreEqual("cut:2:a", new SliceTarget(false, 2, 'a').Name);
        Assert.AreEqual("cut:2", new SliceTarget(false, 2).Name);
        Assert.AreEqual("piece:3", new SliceTarget(true, 3).Name);

        Assert.AreEqual(new SliceTarget(false, 2, 'b'), SliceTarget.Parse("cut:2:b"));
        Assert.AreEqual(new SliceTarget(true, 3), SliceTarget.Parse("piece:3"));
        Assert.IsNull(SliceTarget.Parse("cut:2:c"));
        Assert.IsNull(SliceTarget.Parse("piece:3:a"));
        Assert.IsNull(SliceTarget.Parse("node:0:1"));
        Assert.IsNull(SliceTarget.Parse(null));
    }

    [TestMethod]
    public void CountUpTest()
    {
        Assert.AreEqual("Mouse3", SliceSession.CountUp("Mouse3", 0));
        Assert.AreEqual("Mouse10", SliceSession.CountUp("Mouse3", 7));
        Assert.AreEqual("Keyboard_Custom2", SliceSession.CountUp(" Keyboard_Custom1 ", 1));
        Assert.AreEqual("Logo1", SliceSession.CountUp("Logo", 0));
        Assert.AreEqual("Logo3", SliceSession.CountUp("Logo", 2));
        Assert.AreEqual("", SliceSession.CountUp(" ", 2));
    }

    [TestMethod]
    public void IsValidForTest()
    {
        LayoutDocument document = Open();
        document.Select(["Mouse3"]);
        SliceSession slice = SliceSession.Create(document, Led(document, "Mouse3"));
        Assert.IsTrue(slice.IsValidFor(document));

        // Another layout can have the same LED
        Assert.IsFalse(slice.IsValidFor(Open()));
        Assert.IsFalse(slice.IsValidFor(null));

        // Other changes do not matter
        document.ChangeDevice(x => x with { Name = "Test" });
        Assert.IsTrue(slice.IsValidFor(document));

        // The cuts do not fit a LED that changed
        document.Move(5, 0);
        Assert.IsFalse(slice.IsValidFor(document));
        document.Undo();
        Assert.IsTrue(slice.IsValidFor(document));

        document.Variant = KeyboardLayoutType.ISO;
        Assert.IsFalse(slice.IsValidFor(document));
    }

    [TestMethod]
    public void CutTest()
    {
        LayoutDocument document = Open();
        SliceSession slice = SliceSession.Create(document, Led(document, "Mouse3"));
        Assert.IsTrue(slice.HasImagesOrData);
        Assert.HasCount(1, slice.Pieces);
        Assert.AreEqual("Drag cuts across the shape to slice it.", GetError(slice));

        // On whole mm, the pieces from left to right
        Cut(slice, 20.2, -5, 19.8, 15);
        Assert.AreEqual((new ShapePoint(20, -5), new ShapePoint(20, 15)), slice.Cuts.Single());
        Assert.IsNull(slice.Error);
        CollectionAssert.AreEqual(new[] { 0.0, 20 }, slice.Pieces.Select(x => x.Bounds.X).ToArray());
        CollectionAssert.AreEqual(new[] { "Mouse3", "Mouse4" }, slice.Ids.ToArray());

        Cut(slice, 10, -5, 10, 15);
        CollectionAssert.AreEqual(new[] { "Mouse3", "Mouse4", "Mouse5" }, slice.Ids.ToArray());
        CollectionAssert.AreEqual(new[] { 0.0, 10, 20 }, slice.Pieces.Select(x => x.Bounds.X).ToArray());

        // A click is no cut
        Cut(slice, 30, 5, 30, 5);
        Assert.HasCount(2, slice.Cuts);

        // A cut that ends inside, the shape stays one piece
        Cut(slice, 30, 5, 30, 15);
        Assert.AreEqual("Cut 3 has to start and end outside the shape.", slice.Error);
        Assert.HasCount(1, slice.Pieces);
        Assert.IsTrue(slice.RemoveSelectedCut());
        Assert.IsNull(slice.Error);
        Assert.HasCount(3, slice.Pieces);
    }

    [TestMethod]
    public void DragEndTest()
    {
        LayoutDocument document = Open();
        SliceSession slice = SliceSession.Create(document, Led(document, "Mouse3"));
        Cut(slice, 20, -5, 20, 15);

        // The end moves, Alt ignores the grid
        slice.StartDrag(new SliceTarget(false, 0, 'a'), 20, -5, UNIT, SnapMode.Millimeter, false);
        slice.UpdateDrag(25.5, -5, true);
        Assert.AreEqual(new ShapePoint(25.5, -5), slice.Cuts[0].A);
        Assert.IsTrue(slice.IsDragging);

        // Canceled it goes back
        slice.CancelDrag();
        Assert.AreEqual(new ShapePoint(20, -5), slice.Cuts[0].A);
        Assert.IsFalse(slice.IsDragging);

        // A new cut that is canceled is gone
        slice.StartDrag(null, 10, -5, UNIT, SnapMode.Off, false);
        slice.UpdateDrag(10, 15, false);
        Assert.HasCount(3, slice.Pieces);
        slice.CancelDrag();
        Assert.HasCount(1, slice.Cuts);
        Assert.HasCount(2, slice.Pieces);
    }

    [TestMethod]
    public void NumberingTest()
    {
        LayoutDocument document = Open();
        SliceSession slice = SliceSession.Create(document, Led(document, "Mouse3"));
        Cut(slice, 10, -5, 10, 15);
        Cut(slice, 20, -5, 20, 15);
        Cut(slice, 30, -5, 30, 15);

        // Like Mouse3, 5, 6, 4 from left to right
        slice.StartNumbering();
        Assert.IsTrue(slice.IsNumbering);
        slice.ClickPiece(0);
        slice.ClickPiece(3);
        slice.ClickPiece(3);
        Assert.IsTrue(slice.IsNumbering);
        slice.ClickPiece(1);

        // The last one is the last number
        Assert.IsFalse(slice.IsNumbering);
        CollectionAssert.AreEqual(new[] { 0, 2, 3, 1 }, slice.Numbers.ToArray());
        CollectionAssert.AreEqual(new[] { "Mouse3", "Mouse5", "Mouse6", "Mouse4" }, slice.Ids.ToArray());

        // Another first id counts up the same way, typed ids are kept
        slice.SetId(2, "Mouse8");
        slice.FirstId = "LedStripe1";
        CollectionAssert.AreEqual(new[] { "LedStripe1", "LedStripe3", "Mouse8", "LedStripe2" }, slice.Ids.ToArray());

        // The LEDs come in the order of their numbers
        ImmutableArray<LedLayout> leds = slice.CreateLeds(out string error);
        Assert.IsNull(error);
        CollectionAssert.AreEqual(new[] { "LedStripe1", "LedStripe2", "LedStripe3", "Mouse8" }, leds.Select(x => x.Id).ToArray());
        Assert.AreEqual(new Rectangle(30, 0, 10, 10), new Rectangle(leds[1].X, leds[1].Y, leds[1].Width, leds[1].Height));
        Assert.IsTrue(leds.All(x => (x.Shape == Shape.Custom) && (x.Image == null)));

        // Other pieces start over
        Cut(slice, 35, -5, 35, 15);
        CollectionAssert.AreEqual(new[] { "LedStripe1", "LedStripe2", "LedStripe3", "LedStripe4", "LedStripe5" }, slice.Ids.ToArray());
    }

    [TestMethod]
    public void IdErrorTest()
    {
        LayoutDocument document = Open();
        SliceSession slice = SliceSession.Create(document, Led(document, "Mouse3"));
        Cut(slice, 20, -5, 20, 15);

        slice.SetId(1, "Mouse3");
        Assert.AreEqual("More than one piece has the id 'Mouse3'.", GetError(slice));

        slice.SetId(1, "");
        slice.FirstId = " ";
        Assert.AreEqual("Piece 1 has no id.", GetError(slice));
    }

    [TestMethod]
    public void SplitTest()
    {
        LayoutDocument document = Open();
        SliceSession slice = SliceSession.Create(document, Led(document, "Mouse3"));
        Cut(slice, 20, -5, 20, 15);

        // Mouse2 is taken, Mouse3 is the sliced LED
        slice.FirstId = "Mouse2";
        Assert.AreEqual("There already is a LED 'Mouse2'.", document.Split(slice.LedId, slice.CreateLeds(out _)));

        slice.FirstId = "Mouse3";
        Assert.IsNull(document.Split(slice.LedId, slice.CreateLeds(out _)));

        // In the place of the LED, selected, the variant removes the pieces
        CollectionAssert.AreEqual(new[] { "Mouse1", "Mouse3", "Mouse4", "Mouse2" }, document.Layout!.Leds.Select(x => x.Id).ToArray());
        CollectionAssert.AreEqual(new[] { "Mouse3", "Mouse4" }, document.SelectedLeds.ToArray());
        CollectionAssert.AreEqual(new[] { "Mouse3", "Mouse4" }, document.Layout.Variants[KeyboardLayoutType.ISO].RemovedLeds.ToArray());
        Assert.IsFalse(document.Problems.Any(x => x.Severity == Authoring.LayoutProblemSeverity.Error));

        // One step to undo
        document.Undo();
        CollectionAssert.AreEqual(new[] { "Mouse1", "Mouse3", "Mouse2" }, document.Layout!.Leds.Select(x => x.Id).ToArray());

        Assert.AreEqual("There is no LED 'Mouse7'.", document.Split("Mouse7", slice.CreateLeds(out _)));
    }

    [TestMethod]
    public void NoOverlapTest()
    {
        // A ring of slanted cuts through a circle, the pieces share their edges but do not overlap
        LayoutDocument document = new("Test", LayoutOrigin.Json, """{ "format": 2, "leds": [ { "id": "Fan1", "x": 3.7, "y": 1.3, "w": 47.3, "h": 31.9, "shape": "Circle" } ] }""",
                                      null, null, [], new ImageLibrary());
        SliceSession slice = SliceSession.Create(document, Led(document, "Fan1"));
        for (int i = 0; i < 7; i++)
        {
            double angle = (i * 0.83) + 0.1;
            (double x, double y) = (27.35 + (Math.Cos(angle) * 3.3), 17.25 + (Math.Sin(angle) * 2.1));
            slice.StartDrag(null, x + (Math.Cos(angle + 1.2) * 40), y + (Math.Sin(angle + 1.2) * 40), UNIT, SnapMode.Off, true);
            slice.UpdateDrag(x - (Math.Cos(angle + 1.2) * 40), y - (Math.Sin(angle + 1.2) * 40), true);
            slice.EndDrag(x - (Math.Cos(angle + 1.2) * 40), y - (Math.Sin(angle + 1.2) * 40), true);
        }

        Assert.IsNull(slice.Error);
        Assert.IsNull(document.Split(slice.LedId, slice.CreateLeds(out _)));
        Assert.IsGreaterThan(7, document.View!.Leds.Length);
        Assert.IsEmpty(document.Problems, string.Join(Environment.NewLine, document.Problems));
    }

    [TestMethod]
    public void SplitInVariantTest()
    {
        LayoutDocument document = Open();
        document.Variant = KeyboardLayoutType.JIS;

        SliceSession slice = SliceSession.Create(document, Led(document, "Mouse9"));
        Cut(slice, 20, 35, 20, 55);
        Assert.IsNull(document.Split(slice.LedId, slice.CreateLeds(out _)));

        // Only the variant has the pieces
        CollectionAssert.AreEqual(new[] { "Mouse9", "Mouse10" }, document.Layout!.Variants[KeyboardLayoutType.JIS].Leds.Select(x => x.Id).ToArray());
        Assert.HasCount(3, document.Layout.Leds);
    }

    #endregion

    #region Methods

    private static string GetError(SliceSession slice)
    {
        slice.CreateLeds(out string error);
        return error;
    }

    #endregion
}
