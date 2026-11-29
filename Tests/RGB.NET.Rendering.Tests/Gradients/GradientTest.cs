using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;

namespace RGB.NET.Rendering.Tests.Gradients;

[TestClass]
public class GradientTest
{
    private static readonly Color RED = new(1f, 1, 0, 0);
    private static readonly Color GREEN = new(1f, 0, 1, 0);
    private static readonly Color BLUE = new(1f, 0, 0, 1);

    [TestMethod]
    public void LinearGradientInterpolatesBetweenStops()
    {
        LinearGradient gradient = new(new GradientStop(1, BLUE), new GradientStop(0, RED));

        Assert.AreEqual(RED, gradient.GetColor(0));
        ColorAssert.AreClose(new Color(1, 0.75f, 0, 0.25f), gradient.GetColor(0.25f));
        Assert.AreEqual(BLUE, gradient.GetColor(1));
    }

    [TestMethod]
    public void LinearGradientClipsWithoutWrapping()
    {
        LinearGradient gradient = new(new GradientStop(0.25f, RED), new GradientStop(0.75f, BLUE));

        Assert.AreEqual(RED, gradient.GetColor(-1));
        Assert.AreEqual(BLUE, gradient.GetColor(2));
    }

    [TestMethod]
    public void LinearGradientWrapsToTheFirstStop()
    {
        LinearGradient gradient = new(true, new GradientStop(0, RED), new GradientStop(0.5f, GREEN), new GradientStop(0.75f, BLUE));

        Assert.AreEqual(RED, gradient.GetColor(1));
        ColorAssert.AreClose(new Color(1, 0.5f, 0, 0.5f), gradient.GetColor(0.875f));
        ColorAssert.AreClose(new Color(1, 0.5f, 0, 0.5f), gradient.GetColor(-0.125f));
        ColorAssert.AreClose(new Color(1, 0.5f, 0.5f, 0), gradient.GetColor(2.25f));

        gradient.WrapGradient = false;
        Assert.AreEqual(BLUE, gradient.GetColor(1));
    }

    [TestMethod]
    public void LinearGradientWithStopsAtTheSameOffsetHasAHardEdge()
    {
        LinearGradient gradient = new(new GradientStop(0, RED), new GradientStop(0.5f, RED), new GradientStop(0.5f, BLUE), new GradientStop(1, BLUE));

        Assert.AreEqual(RED, gradient.GetColor(0.49f));
        Assert.AreEqual(BLUE, gradient.GetColor(0.5f));
    }

    [TestMethod]
    public void LinearGradientWithFewStops()
    {
        Assert.AreEqual(Color.Transparent, new LinearGradient().GetColor(0.5f));
        Assert.AreEqual(GREEN, new LinearGradient(new GradientStop(0.2f, GREEN)).GetColor(0.9f));
    }

    [TestMethod]
    public void LinearGradientFollowsStopChanges()
    {
        GradientStop end = new(1, BLUE);
        LinearGradient gradient = new(new GradientStop(0, RED), end);
        int changes = 0;
        gradient.GradientChanged += (_, _) => changes++;

        end.Color = GREEN;
        Assert.AreEqual(GREEN, gradient.GetColor(1));

        gradient.GradientStops.Add(new GradientStop(0.5f, BLUE));
        Assert.AreEqual(BLUE, gradient.GetColor(0.5f));

        gradient.GradientStops.Clear();
        Assert.AreEqual(Color.Transparent, gradient.GetColor(0.5f));

        // the removed stop isn't watched anymore
        end.Color = RED;
        Assert.AreEqual(3, changes);
    }

    [TestMethod]
    public void LinearGradientMovesWithoutChangingTheStops()
    {
        GradientStop start = new(0, RED);
        LinearGradient gradient = new(start, new GradientStop(1, BLUE));

        gradient.Move(90);

        Assert.AreEqual(RED, gradient.GetColor(0.25f));
        ColorAssert.AreClose(new Color(1, 0.5f, 0, 0.5f), gradient.GetColor(0.75f));
        Assert.AreEqual(0, start.Offset);
    }

    [TestMethod]
    public void LinearGradientMoveStaysInRange()
    {
        LinearGradient gradient = new(new GradientStop(0, RED), new GradientStop(1, BLUE));

        // moved by 1.5, the stops left [0..1] and are moved back by 1
        gradient.Move(540);
        ColorAssert.AreClose(new Color(1, 0.75f, 0, 0.25f), gradient.GetColor(0.75f));

        // moved to -2.5, the stops left [0..1] and are moved forward by 2
        gradient.Move(-1080);
        ColorAssert.AreClose(new Color(1, 0.75f, 0, 0.25f), gradient.GetColor(-0.25f));
    }

    [TestMethod]
    public void RainbowGradientGoesThroughTheHues()
    {
        RainbowGradient gradient = new();

        ColorAssert.AreClose(RED, gradient.GetColor(0));
        ColorAssert.AreClose(GREEN, gradient.GetColor(1 / 3.0f), 1E-5f);
        ColorAssert.AreClose(BLUE, gradient.GetColor(2 / 3.0f), 1E-5f);
    }

    [TestMethod]
    public void RainbowGradientMovesItsHues()
    {
        RainbowGradient gradient = new();

        gradient.Move(120);
        Assert.AreEqual(-120, gradient.StartHue);
        ColorAssert.AreClose(BLUE, gradient.GetColor(0), 1E-5f);

        gradient.Move(-920);
        Assert.AreEqual(80, gradient.StartHue);
        Assert.AreEqual(440, gradient.EndHue);
    }

    [TestMethod]
    public void AdvanceRunsOncePerFrameAndAdvancesDecorators()
    {
        RainbowGradient gradient = new();
        TestGradientDecorator decorator = new();
        gradient.AddDecorator(decorator);

        gradient.Advance(TestTime.Frame(1));
        gradient.Advance(TestTime.Frame(1));
        Assert.AreEqual(1, decorator.AdvanceCount);

        gradient.Advance(TestTime.Frame(2));
        Assert.AreEqual(2, decorator.AdvanceCount);
    }

    [TestMethod]
    [DataRow(0.25f, 0.9f, 0.25f)]
    [DataRow(-0.5f, 0.5f, -0.5f)]
    public void LinearOffsetIsTheProjection(float x, float y, float expected)
        => Assert.AreEqual(expected, GradientHelper.CalculateLinearGradientOffset(new Point(0, 0.5f), new Point(1, 0.5f), new Point(x, y)), 1E-6f);

    [TestMethod]
    public void LinearOffsetWorksDiagonally()
    {
        Assert.AreEqual(0.5f, GradientHelper.CalculateLinearGradientOffset(new Point(0, 0), new Point(1, 1), new Point(1, 0)), 1E-6f);
        Assert.AreEqual(0, GradientHelper.CalculateLinearGradientOffset(new Point(0.5f, 0.5f), new Point(0.5f, 0.5f), new Point(1, 0)));
    }

    private sealed class TestGradientDecorator : Decorator, IGradientDecorator
    {
        public int AdvanceCount { get; private set; }

        protected override void AdvanceCore(in FrameTime time) => AdvanceCount++;
    }
}
