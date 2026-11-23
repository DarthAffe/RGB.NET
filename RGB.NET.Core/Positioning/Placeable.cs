using System;
using System.Runtime.CompilerServices;
using System.Threading;

namespace RGB.NET.Core;

/// <summary>
/// Represents a placeable element.
/// </summary>
/// <remarks>
/// The setters can be called from any thread. Changes are applied under the <see cref="LayoutLock"/>, notifications are raised after it is released.
/// </remarks>
public class Placeable : AbstractBindable, IPlaceable
{
    #region Properties & Fields

    private Placeable? _layoutParent;
    private bool _isSizeSet;

    /// <summary>
    /// Gets the parent this placeable is placed in.
    /// </summary>
    protected IPlaceable? Parent { get; }

    /// <summary>
    /// Gets the lock guarding the placement of this placeable.
    /// A placeable placed in another <see cref="Placeable"/> shares the lock of its parent.
    /// </summary>
    protected Lock LayoutLock { get; }

    /// <inheritdoc />
    public Point Location
    {
        get;
        set => SetPlacement(ref field, value);
    }

    private Size _size;
    /// <inheritdoc />
    /// <remarks>
    /// Once set, the size is no longer changed by <see cref="SetImplicitSize"/>.
    /// </remarks>
    public Size Size
    {
        get => _size;
        set => SetSize(value, true);
    }

    /// <inheritdoc />
    public Scale Scale
    {
        get;
        set => SetPlacement(ref field, value);
    } = new(1);

    /// <inheritdoc />
    public Rotation Rotation
    {
        get;
        set => SetPlacement(ref field, value);
    }

    /// <inheritdoc />
    public Point ActualLocation { get; private set; }

    /// <inheritdoc />
    public Size ActualSize { get; private set; }

    /// <inheritdoc />
    public Rectangle Boundary { get; private set; }

    #endregion

    #region Events

    /// <inheritdoc />
    public event EventHandler<EventArgs>? BoundaryChanged;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="Placeable" /> class.
    /// </summary>
    public Placeable()
    {
        this.LayoutLock = new Lock();
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Placeable" /> class.
    /// </summary>
    /// <param name="parent">The parent this placeable is placed in.</param>
    public Placeable(IPlaceable parent)
    {
        this.Parent = parent;
        this._layoutParent = parent as Placeable;
        this.LayoutLock = _layoutParent?.LayoutLock ?? new Lock();

        lock (LayoutLock)
            UpdateActualPlaceableData();

        Parent.BoundaryChanged += ParentOnBoundaryChanged;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Placeable" /> class.
    /// </summary>
    /// <param name="location">The location of this placeable.</param>
    /// <param name="size">The size of this placeable.</param>
    public Placeable(Point location, Size size)
        : this()
    {
        this.Location = location;
        this.Size = size;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Placeable" /> class.
    /// </summary>
    /// <param name="parent">The parent placeable this placeable is placed in.</param>
    /// <param name="location">The location of this placeable.</param>
    /// <param name="size">The size of this placeable.</param>
    public Placeable(IPlaceable parent, Point location, Size size)
        : this(parent)
    {
        this.Location = location;
        this.Size = size;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Updates the <see cref="ActualSize"/>, <see cref="ActualLocation"/> and <see cref="Boundary"/> based on the <see cref="Size"/>, <see cref="Scale"/> and <see cref="Rotation"/>.
    /// </summary>
    /// <remarks>
    /// Called inside the <see cref="LayoutLock"/>.
    /// </remarks>
    protected virtual void UpdateActualPlaceableData()
    {
        if (Parent != null)
        {
            Size actualSize = Size * Parent.Scale;
            Point actualLocation = (Location * Parent.Scale);
            Rectangle boundary = new(actualLocation, actualSize);

            if (Parent.Rotation.IsRotated)
            {
                Point parentCenter = new Rectangle(Parent.ActualSize).Center;
                Point actualParentCenter = new Rectangle(Parent.Boundary.Size).Center;
                Point centerOffset = new(actualParentCenter.X - parentCenter.X, actualParentCenter.Y - parentCenter.Y);

                actualLocation = actualLocation.Rotate(Parent.Rotation, new Rectangle(Parent.ActualSize).Center) + centerOffset;
                boundary = new Rectangle(boundary.Rotate(Parent.Rotation, new Rectangle(Parent.ActualSize).Center)).Translate(centerOffset);
            }

            ActualLocation = actualLocation;
            ActualSize = actualSize;
            Boundary = boundary;
        }
        else
        {
            ActualLocation = Location;
            ActualSize = Size * Scale;
            Boundary = new Rectangle(Location, new Rectangle(new Rectangle(Location, ActualSize).Rotate(Rotation)).Size);
        }
    }

    /// <summary>
    /// Called inside the <see cref="LayoutLock"/> after the placement of this placeable or one of its children was changed.
    /// </summary>
    /// <remarks>
    /// Changes caused by the parent are not reported, the parent already reported them.
    /// </remarks>
    protected virtual void OnLayoutChanged() => _layoutParent?.OnLayoutChanged();

    /// <summary>
    /// Sets the <see cref="Size"/> unless it was set explicitly.
    /// </summary>
    /// <param name="size">The size derived from the content of this placeable.</param>
    protected void SetImplicitSize(Size size) => SetSize(size, false);

    /// <summary>
    /// Stops following the <see cref="IPlaceable.Boundary"/> of the <see cref="Parent"/>.
    /// </summary>
    protected internal void ReleaseParent()
    {
        if (Parent == null) return;

        lock (LayoutLock)
            _layoutParent = null;

        Parent.BoundaryChanged -= ParentOnBoundaryChanged;
    }

    private void ParentOnBoundaryChanged(object? sender, EventArgs args) => OnParentBoundaryChanged();

    /// <summary>
    /// Called when the <see cref="IPlaceable.Boundary"/> of the <see cref="Parent"/> was changed.
    /// </summary>
    protected virtual void OnParentBoundaryChanged()
    {
        (Point actualLocation, Size actualSize, Rectangle boundary) old;
        lock (LayoutLock)
        {
            old = (ActualLocation, ActualSize, Boundary);
            UpdateActualPlaceableData();
        }

        RaiseActualPlaceableDataChanged(old);
    }

    private void SetPlacement<T>(ref T storage, T value, [CallerMemberName] string? propertyName = null)
    {
        (Point actualLocation, Size actualSize, Rectangle boundary) old;
        lock (LayoutLock)
        {
            if (!RequiresUpdate(ref storage, value)) return;

            storage = value;
            old = ApplyPlacementChange();
        }

        OnPropertyChanged(propertyName);
        RaiseActualPlaceableDataChanged(old);
    }

    private void SetSize(Size size, bool isExplicit)
    {
        (Point actualLocation, Size actualSize, Rectangle boundary) old;
        lock (LayoutLock)
        {
            if (isExplicit) _isSizeSet = true;
            else if (_isSizeSet) return;

            if (!RequiresUpdate(ref _size, size)) return;

            _size = size;
            old = ApplyPlacementChange();
        }

        OnPropertyChanged(nameof(Size));
        RaiseActualPlaceableDataChanged(old);
    }

    private (Point actualLocation, Size actualSize, Rectangle boundary) ApplyPlacementChange()
    {
        (Point, Size, Rectangle) old = (ActualLocation, ActualSize, Boundary);
        UpdateActualPlaceableData();
        OnLayoutChanged();
        return old;
    }

    // Compares against the current values, another thread may cause a duplicate notification but none is lost.
    private void RaiseActualPlaceableDataChanged((Point actualLocation, Size actualSize, Rectangle boundary) old)
    {
        if (ActualLocation != old.actualLocation) OnPropertyChanged(nameof(ActualLocation));
        if (ActualSize != old.actualSize) OnPropertyChanged(nameof(ActualSize));
        if (Boundary != old.boundary)
        {
            OnPropertyChanged(nameof(Boundary));
            OnBoundaryChanged();
        }
    }

    /// <summary>
    /// Called when the <see cref="Boundary"/> property was changed.
    /// </summary>
    protected virtual void OnBoundaryChanged() => BoundaryChanged?.Invoke(this, EventArgs.Empty);

    #endregion
}
