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
/// </remarks>
[DebuggerDisplay("{Id} {Color}")]
public sealed class Led : Placeable
{
    #region Properties & Fields

    private readonly RGBDevice _device;
    private (Point actualLocation, Size actualSize, Rectangle boundary) _beforeDeviceChange;
    private Rectangle _previousAbsoluteBoundary;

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
    /// Gets a rectangle representing the logical location of the <see cref="Led"/> on the <see cref="RGBSurface"/>.
    /// </summary>
    public Rectangle AbsoluteBoundary { get; private set; }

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
    /// Initializes a new instance of the <see cref="Led"/> class.
    /// </summary>
    /// <param name="device">The <see cref="IRGBDevice"/> the <see cref="Led"/> is associated with.</param>
    /// <param name="id">The <see cref="LedId"/> of the <see cref="Led"/>.</param>
    /// <param name="location">The physical location of the <see cref="Led"/> relative to the <see cref="Device"/>.</param>
    /// <param name="size">The size of the <see cref="Led"/>.</param>
    internal Led(RGBDevice device, LedId id, Point location, Size size)
        : base(device)
    {
        this._device = device;
        this.Id = id;
        this.Location = location;
        this.Size = size;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void UpdateActualPlaceableData()
    {
        base.UpdateActualPlaceableData();

        // Parent instead of Device, this already runs in the base constructor
        _previousAbsoluteBoundary = AbsoluteBoundary;
        AbsoluteBoundary = Boundary.Translate(Parent!.Location);
    }

    /// <summary>
    /// Recalculates the placement after the placement of the device changed. Called inside the layout lock of the device.
    /// </summary>
    internal void ApplyDevicePlacement() => _beforeDeviceChange = ApplyParentPlacement();

    /// <summary>
    /// Raises the notifications for the last <see cref="ApplyDevicePlacement"/>. Called after the layout lock of the device was released.
    /// </summary>
    internal void RaiseDevicePlacementChanged() => RaisePlacementChanged(_beforeDeviceChange);

    private protected override void RaisePlacementChanged((Point actualLocation, Size actualSize, Rectangle boundary) old)
    {
        base.RaisePlacementChanged(old);

        // a moved device doesn't change the boundary, only the absolute one
        if (AbsoluteBoundary != _previousAbsoluteBoundary)
            // ReSharper disable once ExplicitCallerInfoArgument
            OnPropertyChanged(nameof(AbsoluteBoundary));
    }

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
}