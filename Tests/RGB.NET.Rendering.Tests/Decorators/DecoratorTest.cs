using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;

namespace RGB.NET.Rendering.Tests.Decorators;

[TestClass]
public class DecoratorTest
{
    private static readonly Color RED = new(1f, 1, 0, 0);

    [TestMethod]
    public void AddingCallsOnAttachedOnce()
    {
        TestBrush brush = new(RED);
        TestDecorator decorator = new("decorator");

        brush.AddDecorator(decorator);
        brush.AddDecorator(decorator);

        Assert.HasCount(1, brush.Decorators);
        CollectionAssert.AreEqual(new IDecoratable[] { brush }, decorator.Attached);
        CollectionAssert.AreEqual(new IDecoratable[] { brush }, decorator.DecoratedObjects);
    }

    [TestMethod]
    public void RemovingCallsOnDetached()
    {
        TestBrush brush = new(RED);
        TestDecorator decorator = new("decorator");
        brush.AddDecorator(decorator);

        Assert.IsTrue(brush.RemoveDecorator(decorator));
        Assert.IsFalse(brush.RemoveDecorator(decorator));

        Assert.IsEmpty(brush.Decorators);
        CollectionAssert.AreEqual(new IDecoratable[] { brush }, decorator.Detached);
        Assert.IsEmpty(decorator.DecoratedObjects);
    }

    [TestMethod]
    public void NonGenericRemoveChecksTheType()
    {
        TestBrush brush = new(RED);
        TestDecorator decorator = new("decorator");
        brush.AddDecorator(decorator);

        IDecoratable decoratable = brush;
        Assert.IsFalse(decoratable.RemoveDecorator(new OtherDecorator()));
        Assert.IsTrue(decoratable.RemoveDecorator(decorator));
        Assert.IsEmpty(brush.Decorators);
    }

    [TestMethod]
    public void RemoveAllDecoratorsDetachesAll()
    {
        TestBrush brush = new(RED);
        TestDecorator decorator1 = new("1");
        TestDecorator decorator2 = new("2");
        brush.AddDecorator(decorator1);
        brush.AddDecorator(decorator2);

        brush.RemoveAllDecorators();

        Assert.IsEmpty(brush.Decorators);
        Assert.HasCount(1, decorator1.Detached);
        Assert.HasCount(1, decorator2.Detached);
    }

    [TestMethod]
    public void DetachRemovesFromAllObjects()
    {
        TestBrush brush1 = new(RED);
        TestBrush brush2 = new(RED);
        TestDecorator decorator = new("decorator");
        brush1.AddDecorator(decorator);
        brush2.AddDecorator(decorator);

        decorator.Detach();

        Assert.IsEmpty(brush1.Decorators);
        Assert.IsEmpty(brush2.Decorators);
        Assert.IsEmpty(decorator.DecoratedObjects);
    }

    [TestMethod]
    public void DisabledDecoratorDoesNotAdvance()
    {
        TestDecorator decorator = new("decorator") { IsEnabled = false };
        decorator.Advance(TestTime.Frame(1));
        Assert.AreEqual(0, decorator.AdvanceCount);

        decorator.AdvanceIfDisabled = true;
        decorator.Advance(TestTime.Frame(2));
        Assert.AreEqual(1, decorator.AdvanceCount);
    }
}
