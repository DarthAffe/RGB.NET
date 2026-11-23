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
        public bool LockHeldOnLayoutChanged { get; private set; }

        public Lock Lock => LayoutLock;

        public TestPlaceable() { }

        public TestPlaceable(IPlaceable parent)
            : base(parent)
        { }

        protected override void OnLayoutChanged()
        {
            LayoutChangedCount++;
            LockHeldOnLayoutChanged = LayoutLock.IsHeldByCurrentThread;

            base.OnLayoutChanged();
        }

        public void Release() => ReleaseParent();

        public void SetSizeFromContent(Size size) => SetImplicitSize(size);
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
    public void BoundaryChangedIsRaisedOnlyOnChange()
    {
        Placeable placeable = new(new Point(0, 0), new Size(10, 10));
        int count = 0;
        placeable.BoundaryChanged += (_, _) => count++;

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
        placeable.BoundaryChanged += (_, _) => lockHeld = placeable.Lock.IsHeldByCurrentThread;

        placeable.Size = new Size(1, 1);

        Assert.IsFalse(lockHeld);
        Assert.IsTrue(placeable.LockHeldOnLayoutChanged);
    }

    [TestMethod]
    public void ChildFollowsParent()
    {
        Placeable parent = new(new Point(0, 0), new Size(10, 10));
        TestPlaceable child = new(parent) { Location = new Point(2, 3), Size = new Size(1, 1) };
        int count = 0;
        child.BoundaryChanged += (_, _) => count++;

        parent.Scale = new Scale(2);

        Assert.AreEqual(1, count);
        Assert.AreEqual(new Rectangle(4, 6, 2, 2), child.Boundary);
    }

    [TestMethod]
    public void ChildCreatedInScaledParentIsScaled()
    {
        Placeable parent = new(new Point(0, 0), new Size(10, 10)) { Scale = new Scale(2) };
        Placeable child = new(parent, new Point(1, 1), new Size(1, 1));

        Assert.AreEqual(new Rectangle(2, 2, 2, 2), child.Boundary);
    }

    [TestMethod]
    public void ChildSharesLayoutLockOfParent()
    {
        TestPlaceable parent = new();
        TestPlaceable child = new(parent);

        Assert.AreSame(parent.Lock, child.Lock);
    }

    [TestMethod]
    public void ChildChangesAreReportedToParent()
    {
        TestPlaceable parent = new();
        TestPlaceable child = new(parent);

        child.Location = new Point(1, 1);
        Assert.AreEqual(1, parent.LayoutChangedCount);

        parent.Scale = new Scale(2);
        Assert.AreEqual(2, parent.LayoutChangedCount);
        Assert.AreEqual(1, child.LayoutChangedCount);
    }

    [TestMethod]
    public void ReleasedChildStopsFollowingParent()
    {
        TestPlaceable parent = new();
        TestPlaceable child = new(parent) { Size = new Size(1, 1) };
        child.Release();
        int count = 0;
        child.BoundaryChanged += (_, _) => count++;

        parent.Scale = new Scale(2);
        Assert.AreEqual(0, count);
        Assert.AreEqual(new Size(1, 1), child.ActualSize);

        child.Location = new Point(1, 1);
        Assert.AreEqual(2, parent.LayoutChangedCount);
    }

    [TestMethod]
    public void ImplicitSizeIsUsedUntilSizeIsSet()
    {
        TestPlaceable placeable = new();

        placeable.SetSizeFromContent(new Size(5, 5));
        Assert.AreEqual(new Size(5, 5), placeable.Size);

        placeable.Size = new Size(2, 2);
        placeable.SetSizeFromContent(new Size(7, 7));
        Assert.AreEqual(new Size(2, 2), placeable.Size);
    }

    #endregion
}
