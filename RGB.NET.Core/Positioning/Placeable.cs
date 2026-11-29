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

    private bool _isSizeSet;

    /// <summary>
    /// Gets the lock guarding the placement of this placeable.
    /// </summary>
    protected internal Lock LayoutLock { get; } = new();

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

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="Placeable" /> class.
    /// </summary>
    public Placeable()
    { }

    /// <summary>
    /// Initializes a new instance of the <see cref="Placeable" /> class.
    /// </summary>
    /// <param name="location">The location of this placeable.</param>
    /// <param name="size">The size of this placeable.</param>
    public Placeable(Point location, Size size)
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
        ActualLocation = Location;
        ActualSize = Size * Scale;
        Boundary = new Rectangle(Location, new Rectangle(Location, ActualSize).GetRotatedBounds(Rotation).Size);
    }

    /// <summary>
    /// Called inside the <see cref="LayoutLock"/> after the placement of this placeable was changed.
    /// </summary>
    protected virtual void OnLayoutChanged() { }

    /// <summary>
    /// Called after the <see cref="LayoutLock"/> was released and the notifications of a change reported by <see cref="OnLayoutChanged"/> were raised.
    /// </summary>
    protected virtual void OnLayoutApplied() { }

    /// <summary>
    /// Sets the <see cref="Size"/> unless it was set explicitly.
    /// </summary>
    /// <param name="size">The size derived from the content of this placeable.</param>
    /// <returns><c>true</c> if the size was changed; otherwise, <c>false</c>.</returns>
    protected bool SetImplicitSize(Size size) => SetSize(size, false);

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
        RaisePlacementChanged(old);
        OnLayoutApplied();
    }

    private bool SetSize(Size size, bool isExplicit)
    {
        (Point actualLocation, Size actualSize, Rectangle boundary) old;
        lock (LayoutLock)
        {
            if (isExplicit) _isSizeSet = true;
            else if (_isSizeSet) return false;

            if (!RequiresUpdate(ref _size, size)) return false;

            _size = size;
            old = ApplyPlacementChange();
        }

        OnPropertyChanged(nameof(Size));
        RaisePlacementChanged(old);
        OnLayoutApplied();
        return true;
    }

    private (Point actualLocation, Size actualSize, Rectangle boundary) ApplyPlacementChange()
    {
        (Point, Size, Rectangle) old = (ActualLocation, ActualSize, Boundary);
        UpdateActualPlaceableData();
        OnLayoutChanged();
        return old;
    }

    /// <summary>
    /// Raises the notifications for the actual placement values that differ from the specified ones. Called outside the <see cref="LayoutLock"/>.
    /// </summary>
    /// <remarks>
    /// Compares against the current values, another thread may cause a duplicate notification but none is lost.
    /// </remarks>
    /// <param name="old">The placement before the change.</param>
    private protected virtual void RaisePlacementChanged((Point actualLocation, Size actualSize, Rectangle boundary) old)
    {
        if (ActualLocation != old.actualLocation) OnPropertyChanged(nameof(ActualLocation));
        if (ActualSize != old.actualSize) OnPropertyChanged(nameof(ActualSize));
        if (Boundary != old.boundary) OnPropertyChanged(nameof(Boundary));
    }

    #endregion
}
