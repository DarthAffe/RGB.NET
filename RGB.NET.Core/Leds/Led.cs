// ReSharper disable MemberCanBePrivate.Global

using System.Diagnostics;
using RGB.NET.Core.Provider;

namespace RGB.NET.Core;

/// <inheritdoc />
/// <summary>
/// Represents a single LED of a RGB-device.
/// </summary>
/// <remarks>
/// The colors live in the slot of the LED on its device, the LED only points to it.
/// The placement of the LED only changes through <see cref="IRGBDevice.ConfigureLeds"/> and follows the placement of its device.
/// It is guarded by the layout lock of the device, notifications are raised after it is released.
/// </remarks>
[DebuggerDisplay("{Id} {Color}")]
public sealed class Led : AbstractBindable
{
    #region Properties & Fields

    private Geometry _reported;

    private readonly RGBDevice _device;
    /// <summary>
    /// Gets the <see cref="IRGBDevice"/> this <see cref="Led"/> is associated with.
    /// </summary>
    public IRGBDevice Device => _device;

    /// <summary>
    /// Gets the <see cref="LedId"/> of the <see cref="Led" />.
    /// </summary>
    public LedId Id { get; }

    /// <summary>
    /// Gets the slot of the LED on its device.
    /// </summary>
    /// <remarks>
    /// It is -1 if the LED is not part of the device (anymore).
    /// It only changes through <see cref="IRGBDevice.ConfigureLeds"/>.
    /// </remarks>
    public int Index { get; internal set; } = -1;

    /// <summary>
    /// Gets the location of the LED relative to the device, without the scale and rotation of the device.
    /// </summary>
    /// <remarks>
    /// It only changes through <see cref="LedCollection.Builder.Place(Led, Point, Size)"/>.
    /// </remarks>
    public Point Location { get; private set; }

    /// <summary>
    /// Gets the size of the LED, without the scale of the device.
    /// </summary>
    /// <remarks>
    /// It only changes through <see cref="LedCollection.Builder.Place(Led, Point, Size)"/>.
    /// </remarks>
    public Size Size { get; private set; }

    /// <summary>
    /// Gets the location of the LED relative to the device, with the scale and rotation of the device.
    /// </summary>
    /// <remarks>
    /// For a rotated device it is the rotated top left corner of the LED.
    /// </remarks>
    public Point ActualLocation { get; private set; }

    /// <summary>
    /// Gets the size of the LED with the scale of the device.
    /// </summary>
    public Size ActualSize { get; private set; }

    /// <summary>
    /// Gets a rectangle containing the whole LED relative to the device, with the scale and rotation of the device.
    /// </summary>
    public Rectangle Boundary { get; private set; }

    /// <summary>
    /// Gets a rectangle representing the logical location of the <see cref="Led"/> on the <see cref="RGBSurface"/>.
    /// </summary>
    public Rectangle AbsoluteBoundary { get; private set; }

    private Shape _shape = Shape.Rectangle;
    /// <summary>
    /// Gets or sets the <see cref="Core.Shape"/> of the <see cref="Led"/>.
    /// </summary>
    /// <remarks>
    /// Inside <see cref="IRGBDevice.ConfigureLeds"/> set it with <see cref="LedCollection.Builder.Place(Led, Point, Size, Shape, string)"/>, so a failed configuration puts it back.
    /// </remarks>
    public Shape Shape
    {
        get => _shape;
        set
        {
            lock (_device.LayoutLock)
                _shape = value;

            RaiseGeometryChanged();
        }
    }

    private string? _shapeData;
    /// <summary>
    /// Gets or sets the data used for by the <see cref="Core.Shape.Custom"/>-<see cref="Core.Shape"/>.
    /// </summary>
    /// <remarks>
    /// Inside <see cref="IRGBDevice.ConfigureLeds"/> set it with <see cref="LedCollection.Builder.Place(Led, Point, Size, Shape, string)"/>, so a failed configuration puts it back.
    /// </remarks>
    public string? ShapeData
    {
        get => _shapeData;
        set
        {
            lock (_device.LayoutLock)
                _shapeData = value;

            RaiseGeometryChanged();
        }
    }

    /// <summary>
    /// Gets or sets the <see cref="Core.Color"/> requested for the next update.
    /// </summary>
    /// <remarks>
    /// Setting it overwrites the previous value instead of blending it.
    /// The device shows the color composited over black, so a transparent color turns the LED off, or over transparent, so a transparent color leaves the LED as it is (<see cref="SurfaceOptions.CompositeOverBlack"/>).
    /// <see cref="Output"/> is the color the device actually got.
    /// Set it from the frame thread, for example in a renderer or <see cref="RGBSurface.Updating"/>, or between frames. The latest write wins.
    /// With <see cref="SurfaceOptions.ClearAfterCommit"/> it is reset to <see cref="Color.Transparent"/> after every commit of the device.
    /// A LED that is not part of its device returns <see cref="Color.Transparent"/> and ignores new values.
    /// </remarks>
    public Color Color
    {
        get
        {
            SlotSet slots = _device.Slots;
            int index = Index;
            return IsInSlots(slots, index) ? slots.Requested[index] : Color.Transparent;
        }
        set
        {
            SlotSet slots = _device.Slots;
            int index = Index;

            // A write racing ConfigureLeds might be lost, the next one wins
            if (IsInSlots(slots, index))
                slots.Requested[index] = value;
        }
    }

    /// <summary>
    /// Gets the last value handed to the device.
    /// </summary>
    /// <remarks>
    /// It has the color corrections applied, is composited as set by <see cref="SurfaceOptions.CompositeOverBlack"/> and rounded to the resolution of the device.
    /// It is always opaque, and opaque black until the LED was driven. A LED that is not part of its device returns <c>default</c>.
    /// </remarks>
    public Color Output
    {
        get
        {
            SlotSet slots = _device.Slots;
            int index = Index;
            return IsInSlots(slots, index) ? slots.Output[index] : default;
        }
    }

    /// <summary>
    /// Gets or sets some custom metadata of this led.
    /// </summary>
    /// <remarks>
    /// Inside <see cref="IRGBDevice.ConfigureLeds"/> set it with <see cref="LedCollection.Builder.SetMetadata(Led, object)"/>, so a failed configuration puts it back.
    /// </remarks>
    public object? LayoutMetadata { get; set; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="Led"/> class.
    /// </summary>
    /// <remarks>
    /// Called inside the layout lock of the device.
    /// </remarks>
    /// <param name="device">The <see cref="IRGBDevice"/> the <see cref="Led"/> is associated with.</param>
    /// <param name="id">The <see cref="LedId"/> of the <see cref="Led"/>.</param>
    /// <param name="location">The physical location of the <see cref="Led"/> relative to the <see cref="Device"/>.</param>
    /// <param name="size">The size of the <see cref="Led"/>.</param>
    internal Led(RGBDevice device, LedId id, Point location, Size size)
    {
        this._device = device;
        this.Id = id;
        this.Location = location;
        this.Size = size;

        ApplyDevicePlacement();

        // New LEDs are reported by LedsChanged, not by their properties
        _reported = GetGeometry();
    }

    #endregion

    #region Methods

    /// <summary>
    /// Changes the location and size.
    /// </summary>
    /// <remarks>
    /// Called inside the layout lock of the device, the notifications follow with <see cref="RaiseGeometryChanged"/>.
    /// </remarks>
    /// <param name="location">The new location relative to the device.</param>
    /// <param name="size">The new size.</param>
    internal void Place(Point location, Size size)
    {
        Location = location;
        Size = size;
        ApplyDevicePlacement();
    }

    /// <summary>
    /// Changes the shape.
    /// </summary>
    /// <remarks>
    /// Called inside the layout lock of the device, the notifications follow with <see cref="RaiseGeometryChanged"/>.
    /// </remarks>
    /// <param name="shape">The new shape.</param>
    /// <param name="shapeData">The new data of a custom shape.</param>
    internal void SetShape(Shape shape, string? shapeData)
    {
        _shape = shape;
        _shapeData = shapeData;
    }

    /// <summary>
    /// Marks the current geometry and shape as reported.
    /// </summary>
    /// <remarks>
    /// Called inside the layout lock of the device for new LEDs, they are reported by <see cref="IRGBDevice.LedsChanged"/>, not by their properties.
    /// </remarks>
    internal void ResetReported() => _reported = GetGeometry();

    /// <summary>
    /// Recalculates the placement from the placement of the device.
    /// </summary>
    /// <remarks>
    /// Called inside the layout lock of the device.
    /// </remarks>
    internal void ApplyDevicePlacement()
    {
        RGBDevice device = _device;
        Scale scale = device.Scale;
        Rotation rotation = device.Rotation;

        Size actualSize = Size * scale;
        Point actualLocation = Location * scale;
        Rectangle boundary = new(actualLocation, actualSize);

        if (rotation.IsRotated)
        {
            // Rotated around the center of the scaled device, then moved so it starts at its location
            Point center = new Rectangle(device.ActualSize).Center;
            Point rotatedCenter = new Rectangle(device.Boundary.Size).Center;
            Point centerOffset = new(rotatedCenter.X - center.X, rotatedCenter.Y - center.Y);

            actualLocation = actualLocation.Rotate(rotation, center) + centerOffset;
            boundary = boundary.GetRotatedBounds(rotation, center).Translate(centerOffset);
        }

        ActualLocation = actualLocation;
        ActualSize = actualSize;
        Boundary = boundary;
        AbsoluteBoundary = boundary.Translate(device.Location);
    }

    /// <summary>
    /// Raises the notifications for every geometry and shape property that changed since the last call.
    /// </summary>
    /// <remarks>
    /// Does nothing inside the layout lock of the device, <see cref="IRGBDevice.ConfigureLeds"/> calls it again after the lock was released.
    /// The last reported values are swapped under the lock, so every change is reported once, by whichever thread comes first.
    /// </remarks>
    internal void RaiseGeometryChanged()
    {
        if (_device.LayoutLock.IsHeldByCurrentThread) return;

        Geometry current, reported;
        lock (_device.LayoutLock)
        {
            current = GetGeometry();
            reported = _reported;
            _reported = current;
        }

        if (current == reported) return;

        // ReSharper disable ExplicitCallerInfoArgument
        if (current.Location != reported.Location) OnPropertyChanged(nameof(Location));
        if (current.Size != reported.Size) OnPropertyChanged(nameof(Size));
        if (current.ActualLocation != reported.ActualLocation) OnPropertyChanged(nameof(ActualLocation));
        if (current.ActualSize != reported.ActualSize) OnPropertyChanged(nameof(ActualSize));
        if (current.Boundary != reported.Boundary) OnPropertyChanged(nameof(Boundary));
        if (current.AbsoluteBoundary != reported.AbsoluteBoundary) OnPropertyChanged(nameof(AbsoluteBoundary));
        if (current.Shape != reported.Shape) OnPropertyChanged(nameof(Shape));
        if (current.ShapeData != reported.ShapeData) OnPropertyChanged(nameof(ShapeData));
        // ReSharper restore ExplicitCallerInfoArgument
    }

    private Geometry GetGeometry() => new(Location, Size, ActualLocation, ActualSize, Boundary, AbsoluteBoundary, _shape, _shapeData);

    /// <summary>
    /// Converts the <see cref="Id"/> and the <see cref="Color"/> of this <see cref="Led"/> to a human-readable string.
    /// </summary>
    /// <returns>A string that contains the <see cref="Id"/> and the <see cref="Color"/> of this <see cref="Led"/>. For example "Keyboard_Enter #FFFF0000".</returns>
    public override string ToString() => $"{Id} {Color}";

    private bool IsInSlots(SlotSet slots, int index) => ((uint)index < (uint)slots.Count) && (slots.Leds[index] == this);

    #endregion

    private readonly record struct Geometry(Point Location, Size Size, Point ActualLocation, Size ActualSize, Rectangle Boundary, Rectangle AbsoluteBoundary, Shape Shape, string? ShapeData);
}
