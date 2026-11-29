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
/// It's guarded by the layout lock of the device, notifications are raised after it is released.
/// </remarks>
[DebuggerDisplay("{Id} {Color}")]
public sealed class Led : AbstractBindable
{
    #region Properties & Fields

    private readonly RGBDevice _device;
    private Geometry _reported;

    /// <summary>
    /// Gets the <see cref="IRGBDevice"/> this <see cref="Led"/> is associated with.
    /// </summary>
    public IRGBDevice Device => _device;

    /// <summary>
    /// Gets the <see cref="LedId"/> of the <see cref="Led" />.
    /// </summary>
    public LedId Id { get; }

    /// <summary>
    /// Gets the slot of the LED on its device, -1 if it isn't part of the device (anymore).
    /// It only changes through <see cref="IRGBDevice.ConfigureLeds"/>.
    /// </summary>
    public int Index { get; internal set; } = -1;

    /// <summary>
    /// Gets the location of the LED relative to the device, without the scale and rotation of the device.
    /// It only changes through <see cref="LedCollection.Builder.Place"/>.
    /// </summary>
    public Point Location { get; private set; }

    /// <summary>
    /// Gets the size of the LED, without the scale of the device.
    /// It only changes through <see cref="LedCollection.Builder.Place"/>.
    /// </summary>
    public Size Size { get; private set; }

    /// <summary>
    /// Gets the location of the LED relative to the device, with the scale and rotation of the device.
    /// For a rotated device it's the rotated top left corner of the LED.
    /// </summary>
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

    /// <summary>
    /// Gets or sets the <see cref="Core.Shape"/> of the <see cref="Led"/>.
    /// </summary>
    public Shape Shape
    {
        get;
        set => SetProperty(ref field, value);
    } = Shape.Rectangle;

    /// <summary>
    /// Gets or sets the data used for by the <see cref="Core.Shape.Custom"/>-<see cref="Core.Shape"/>.
    /// </summary>
    public string? ShapeData
    {
        get;
        set => SetProperty(ref field, value);
    }

    /// <summary>
    /// Gets or sets the <see cref="Core.Color"/> requested for the next update. Setting it overwrites the previous value, it isn't blended.
    /// </summary>
    /// <remarks>
    /// The device shows the color composited over black. A color whose alpha rounds to 0 isn't driven, the LED keeps its last <see cref="Output"/>.
    /// A LED that isn't part of its device returns <see cref="Color.Transparent"/> and ignores new values.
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

            // a write racing ConfigureLeds might be lost, the next one wins
            if (IsInSlots(slots, index))
                slots.Requested[index] = value;
        }
    }

    /// <summary>
    /// Gets the last value handed to the device, after the color corrections, composited over black and rounded to the resolution of the device.
    /// </summary>
    /// <remarks>
    /// It's always opaque, and opaque black until the LED was driven. A LED that isn't part of its device returns <c>default</c>.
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
    public object? LayoutMetadata { get; set; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="Led"/> class. Called inside the layout lock of the device.
    /// </summary>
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

        // a new LED is reported by LedsChanged, not by its properties
        _reported = GetGeometry();
    }

    #endregion

    #region Methods

    /// <summary>
    /// Changes the location and size. Called inside the layout lock of the device, the notifications follow with <see cref="RaiseGeometryChanged"/>.
    /// </summary>
    /// <param name="location">The new location relative to the device.</param>
    /// <param name="size">The new size.</param>
    internal void Place(Point location, Size size)
    {
        Location = location;
        Size = size;
        ApplyDevicePlacement();
    }

    /// <summary>
    /// Recalculates the placement from the placement of the device. Called inside the layout lock of the device.
    /// </summary>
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
            // rotated around the center of the scaled device, then moved so the rotated device starts at its location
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
    /// Raises the notifications for every geometry property that changed since the last call. Called outside the layout lock of the device.
    /// </summary>
    /// <remarks>
    /// The last reported values are swapped under the lock, so every change is reported once, by whichever thread comes first.
    /// </remarks>
    internal void RaiseGeometryChanged()
    {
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
        // ReSharper restore ExplicitCallerInfoArgument
    }

    private Geometry GetGeometry() => new(Location, Size, ActualLocation, ActualSize, Boundary, AbsoluteBoundary);

    /// <summary>
    /// Converts the <see cref="Id"/> and the <see cref="Color"/> of this <see cref="Led"/> to a human-readable string.
    /// </summary>
    /// <returns>A string that contains the <see cref="Id"/> and the <see cref="Color"/> of this <see cref="Led"/>. For example "Enter [A: 255, R: 255, G: 0, B: 0]".</returns>
    public override string ToString() => $"{Id} {Color}";

    private bool IsInSlots(SlotSet slots, int index) => ((uint)index < (uint)slots.Count) && (slots.Leds[index] == this);

    #endregion

    #region Operators

    /// <summary>
    /// Converts a <see cref="Led" /> to a <see cref="Core.Color" />.
    /// </summary>
    /// <param name="led">The <see cref="Led"/> to convert.</param>
    /// <returns>The <see cref="Color"/> requested for the next update.</returns>
    public static implicit operator Color(Led led) => led.Color;

    /// <summary>
    /// Converts a <see cref="Led" /> to a <see cref="Rectangle" />.
    /// </summary>
    /// <param name="led">The <see cref="Led"/> to convert.</param>
    public static implicit operator Rectangle(Led led) => led.Boundary;

    #endregion

    private readonly record struct Geometry(Point Location, Size Size, Point ActualLocation, Size ActualSize, Rectangle Boundary, Rectangle AbsoluteBoundary);
}
