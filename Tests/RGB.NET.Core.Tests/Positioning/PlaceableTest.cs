using System.Collections.Generic;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Core.Tests.Positioning;

[TestClass]
public class PlaceableTest
{
    #region Test Types

    private sealed class TestPlaceable : Placeable
    {
        public int LayoutChangedCount { get; private set; }
        public int LayoutAppliedCount { get; private set; }
        public bool LockHeldOnLayoutChanged { get; private set; }
        public bool LockHeldOnLayoutApplied { get; private set; }

        public Lock Lock => LayoutLock;

        protected override void OnLayoutChanged()
        {
            LayoutChangedCount++;
            LockHeldOnLayoutChanged = LayoutLock.IsHeldByCurrentThread;

            base.OnLayoutChanged();
        }

        protected override void OnLayoutApplied()
        {
            LayoutAppliedCount++;
            LockHeldOnLayoutApplied = LayoutLock.IsHeldByCurrentThread;

            base.OnLayoutApplied();
        }

        public bool SetSizeFromContent(Size size) => SetImplicitSize(size);
    }

    #endregion

    #region Tests

    [TestMethod]
    public void DefaultPlacement()
    {
        Placeable placeable = new();

        Assert.AreEqual(new Point(0, 0), placeable.Location);
        Assert.AreEqual(new Size(0, 0), placeable.Size);
        Assert.AreEqual(new Scale(1), placeable.Scale);
        Assert.AreEqual(new Rotation(0), placeable.Rotation);
        Assert.AreEqual(new Rectangle(0, 0, 0, 0), placeable.Boundary);
    }

    [TestMethod]
    public void BoundaryFollowsPlacement()
    {
        Placeable placeable = new(new Point(10, 20), new Size(4, 2)) { Scale = new Scale(2, 3) };

        Assert.AreEqual(new Size(8, 6), placeable.ActualSize);
        Assert.AreEqual(new Rectangle(10, 20, 8, 6), placeable.Boundary);
    }

    [TestMethod]
    public void BoundaryIsNotifiedOnlyOnChange()
    {
        Placeable placeable = new(new Point(0, 0), new Size(10, 10));
        int count = 0;
        placeable.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(Placeable.Boundary)) count++; };

        placeable.Location = new Point(5, 5);
        placeable.Location = new Point(5, 5);
        placeable.Size = new Size(10, 10);

        Assert.AreEqual(1, count);
    }

    [TestMethod]
    public void PropertyChangedIsRaisedForChangedProperties()
    {
        Placeable placeable = new(new Point(0, 0), new Size(10, 10));
        List<string> properties = [];
        placeable.PropertyChanged += (_, args) => properties.Add(args.PropertyName);

        placeable.Location = new Point(5, 5);

        CollectionAssert.AreEquivalent(new[] { nameof(Placeable.Location), nameof(Placeable.ActualLocation), nameof(Placeable.Boundary) }, properties);
    }

    [TestMethod]
    public void NotificationsAreRaisedOutsideTheLock()
    {
        TestPlaceable placeable = new();
        bool lockHeld = true;
        placeable.PropertyChanged += (_, _) => lockHeld = placeable.Lock.IsHeldByCurrentThread;

        placeable.Size = new Size(1, 1);

        Assert.IsFalse(lockHeld);
        Assert.IsTrue(placeable.LockHeldOnLayoutChanged);
        Assert.IsFalse(placeable.LockHeldOnLayoutApplied);
        Assert.AreEqual(1, placeable.LayoutAppliedCount);
    }

    [TestMethod]
    public void RotationChangesOnlyTheBoundary()
    {
        Placeable placeable = new(new Point(10, 20), new Size(20, 10)) { Rotation = new Rotation(90) };

        Assert.AreEqual(new Point(10, 20), placeable.ActualLocation);
        Assert.AreEqual(new Size(20, 10), placeable.ActualSize);
        Assert.IsTrue(placeable.Boundary.IsCloseTo(new Rectangle(10, 20, 10, 20), 0.0001f));
    }

    [TestMethod]
    public void ImplicitSizeIsUsedUntilSizeIsSet()
    {
        TestPlaceable placeable = new();

        Assert.IsTrue(placeable.SetSizeFromContent(new Size(5, 5)));
        Assert.AreEqual(new Size(5, 5), placeable.Size);
        Assert.IsFalse(placeable.SetSizeFromContent(new Size(5, 5)));

        placeable.Size = new Size(2, 2);
        Assert.IsFalse(placeable.SetSizeFromContent(new Size(7, 7)));
        Assert.AreEqual(new Size(2, 2), placeable.Size);
    }

    #endregion
}
