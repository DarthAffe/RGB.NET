using System;
using System.Collections.Generic;
using System.ComponentModel;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;

namespace RGB.NET.Rendering.Tests.Brushes;

[TestClass]
public class BrushTest
{
    private static readonly Color RED = new(1f, 1, 0, 0);
    private static readonly BrushContext CONTEXT = new(new Rectangle(0, 0, 10, 10), TestTime.Frame(1));

    private static Color[] Render(IBrush brush, int count = 3)
    {
        Color[] results = new Color[count];
        brush.Render(CONTEXT, new RenderTarget[count], results);
        return results;
    }

    [TestMethod]
    public void RenderWritesOneColorPerTarget()
    {
        Color[] results = new Color[5];
        new TestBrush(RED).Render(CONTEXT, new RenderTarget[3], results);

        CollectionAssert.AreEqual(new[] { RED, RED, RED, default, default }, results);
    }

    [TestMethod]
    public void RenderThrowsIfResultsAreTooShort()
        => Assert.ThrowsExactly<ArgumentException>(() => new TestBrush(RED).Render(CONTEXT, new RenderTarget[3], new Color[2]));

    [TestMethod]
    public void DecoratorsAreAppliedInAscendingOrder()
    {
        List<string> log = [];
        TestBrush brush = new(RED);
        brush.AddDecorator(new TestDecorator("c", log) { Order = 2 });
        brush.AddDecorator(new TestDecorator("a", log) { Order = -1 });
        brush.AddDecorator(new TestDecorator("b1", log) { Order = 1 });
        brush.AddDecorator(new TestDecorator("b2", log) { Order = 1 });

        Render(brush);

        CollectionAssert.AreEqual(new[] { "a", "b1", "b2", "c" }, log);
    }

    [TestMethod]
    public void ChangedOrderIsUsedOnNextRender()
    {
        List<string> log = [];
        TestBrush brush = new(RED);
        TestDecorator first = new("first", log);
        brush.AddDecorator(first);
        brush.AddDecorator(new TestDecorator("second", log) { Order = 1 });

        first.Order = 2;
        Render(brush);

        CollectionAssert.AreEqual(new[] { "second", "first" }, log);
        Assert.AreSame(first, brush.Decorators[1]);
    }

    [TestMethod]
    public void DisabledDecoratorsAreSkipped()
    {
        List<string> log = [];
        TestBrush brush = new(RED);
        brush.AddDecorator(new TestDecorator("enabled", log));
        brush.AddDecorator(new TestDecorator("disabled", log) { IsEnabled = false });

        Render(brush);

        CollectionAssert.AreEqual(new[] { "enabled" }, log);
    }

    [TestMethod]
    public void BrightnessAndOpacityAreAppliedAfterDecorators()
    {
        TestBrush brush = new(RED) { Brightness = 0.5f, Opacity = 0.25f };
        brush.AddDecorator(new TestDecorator("white") { OnApply = (_, colors) => colors.Fill(new Color(1f, 1, 1, 1)) });

        foreach (Color color in Render(brush))
            ColorAssert.AreClose(new Color(0.25f, 0.5f, 0.5f, 0.5f), color);
    }

    [TestMethod]
    [DataRow(1.5f, 1.0f)]
    [DataRow(-1.0f, 0.0f)]
    public void BrightnessAndOpacityAreLimited(float value, float expected)
    {
        TestBrush brush = new(new Color(1f, 1, 1, 1)) { Brightness = value, Opacity = value };

        foreach (Color color in Render(brush))
            ColorAssert.AreClose(new Color(expected, expected, expected, expected), color);
    }

    [TestMethod]
    public void DecoratorRemovingItselfDoesNotChangeTheCurrentRender()
    {
        List<string> log = [];
        TestBrush brush = new(RED);
        brush.AddDecorator(new TestDecorator("self", log) { OnApply = (decorator, _) => decorator.Detach() });
        brush.AddDecorator(new TestDecorator("other", log) { Order = 1 });

        Render(brush);
        Render(brush);

        CollectionAssert.AreEqual(new[] { "self", "other", "other" }, log);
    }

    [TestMethod]
    public void AdvanceRunsOncePerFrame()
    {
        TestBrush brush = new(RED);
        TestDecorator decorator = new("decorator");
        brush.AddDecorator(decorator);

        brush.Advance(TestTime.Frame(1));
        brush.Advance(TestTime.Frame(1));
        Assert.AreEqual(1, brush.AdvanceCount);
        Assert.AreEqual(1, decorator.AdvanceCount);

        brush.Advance(TestTime.Frame(2));
        Assert.AreEqual(2, brush.AdvanceCount);
        Assert.AreEqual(2, decorator.AdvanceCount);
    }

    [TestMethod]
    public void SharedDecoratorAdvancesOncePerFrame()
    {
        TestDecorator decorator = new("decorator");
        TestBrush brush1 = new(RED);
        TestBrush brush2 = new(RED);
        brush1.AddDecorator(decorator);
        brush2.AddDecorator(decorator);

        brush1.Advance(TestTime.Frame(1));
        brush2.Advance(TestTime.Frame(1));

        Assert.AreEqual(1, decorator.AdvanceCount);
    }

    [TestMethod]
    public void SolidColorBrushFillsItsColor()
    {
        SolidColorBrush brush = new(RED);
        List<string> changed = [];
        ((INotifyPropertyChanged)brush).PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        CollectionAssert.AreEqual(new[] { RED, RED, RED }, Render(brush));

        Color blue = new(1f, 0, 0, 1);
        brush.Color = blue;
        CollectionAssert.AreEqual(new[] { blue, blue, blue }, Render(brush));
        CollectionAssert.AreEqual(new[] { nameof(SolidColorBrush.Color) }, changed);
    }
}
