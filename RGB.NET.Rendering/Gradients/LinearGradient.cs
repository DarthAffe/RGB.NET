// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <inheritdoc />
/// <summary>
/// Represents a linear interpolated gradient with n stops.
/// </summary>
/// <remarks>
/// The stops are copied to a sorted snapshot on every change, on the thread making it, so the gradient can be rendered while the stops are edited.
/// The colors between two stops are interpolated with <see cref="Color.Lerp"/>, so a stop with <see cref="Color.Transparent"/> fades out without getting darker.
/// </remarks>
public sealed class LinearGradient : Gradient
{
    #region Properties & Fields

    private GradientStop[] _subscribedStops = [];
    private volatile Stop[] _stops = [];
    private float _shift;

    /// <summary>
    /// Gets the stops of this gradient.
    /// </summary>
    /// <remarks>
    /// They do not need to be sorted.
    /// </remarks>
    public ObservableCollection<GradientStop> GradientStops { get; } = [];

    /// <summary>
    /// Gets or sets a bool indicating whether the gradient wraps around if there is not a second stop to take.
    /// Example: There are stops at offset 0.0, 0.5 and 0.75.
    /// Without wrapping offset 1.0 is calculated the same as 0.75; with wrapping it is the same as 0.0.
    /// </summary>
    public bool WrapGradient
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
                OnGradientChanged();
        }
    }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="LinearGradient"/> class.
    /// </summary>
    /// <param name="gradientStops">The stops of the gradient.</param>
    public LinearGradient(params GradientStop[] gradientStops)
        : this(false, gradientStops)
    { }

    /// <summary>
    /// Initializes a new instance of the <see cref="LinearGradient"/> class.
    /// </summary>
    /// <param name="wrapGradient">A bool indicating whether the gradient wraps around (see <see cref="WrapGradient"/>).</param>
    /// <param name="gradientStops">The stops of the gradient.</param>
    public LinearGradient(bool wrapGradient, params GradientStop[] gradientStops)
    {
        this.WrapGradient = wrapGradient;

        foreach (GradientStop gradientStop in gradientStops)
            GradientStops.Add(gradientStop);

        GradientStops.CollectionChanged += OnGradientStopsChanged;
        SubscribeStops();
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    /// <summary>
    /// Gets the linear interpolated color at the specified offset.
    /// </summary>
    public override Color GetColor(float offset)
    {
        int beforeIndex = 0;
        return GetColor(_stops, _shift, WrapGradient, offset, ref beforeIndex);
    }

    /// <inheritdoc />
    /// <remarks>
    /// All colors are taken from the same state of the gradient, even if it is changed meanwhile.
    /// </remarks>
    public override void GetColors(ReadOnlySpan<float> offsets, Span<Color> results)
    {
        if (results.Length < offsets.Length) throw new ArgumentException("The results are shorter than the offsets.", nameof(results));

        Stop[] stops = _stops;
        float shift = _shift;
        bool wrapGradient = WrapGradient;

        int beforeIndex = 0;
        for (int i = 0; i < offsets.Length; i++)
            results[i] = GetColor(stops, shift, wrapGradient, offsets[i], ref beforeIndex);
    }

    private static Color GetColor(Stop[] stops, float shift, bool wrapGradient, float offset, ref int beforeIndex)
    {
        if (stops.Length == 0) return Color.Transparent;
        if (stops.Length == 1) return stops[0].Color;

        offset -= shift;

        float first = stops[0].Offset;
        if (wrapGradient)
        {
            float remainder = (offset - first) % 1.0f;
            offset = first + (remainder < 0 ? remainder + 1.0f : remainder);
        }
        else
            offset = Math.Clamp(offset, first, stops[^1].Offset);

        // Offsets next to each other are usually close, so the search starts at the stop of the last one
        if (stops[beforeIndex].Offset > offset)
            beforeIndex = 0;

        while (((beforeIndex + 1) < stops.Length) && (stops[beforeIndex + 1].Offset <= offset))
            beforeIndex++;

        Stop before = stops[beforeIndex];
        if (before.Offset >= offset) return before.Color;

        // Past the last stop only with wrapping, the next one is the first stop of the next cycle
        Stop after = (beforeIndex + 1) < stops.Length ? stops[beforeIndex + 1] : new Stop(first + 1.0f, stops[0].Color);
        return Color.Lerp(before.Color, after.Color, (offset - before.Offset) / (after.Offset - before.Offset));
    }

    /// <inheritdoc />
    /// <remarks>
    /// 360 units move the gradient by an offset of 1. The stops themselves do not change.
    /// </remarks>
    public override void Move(float offset)
    {
        Stop[] stops = _stops;
        float shift = _shift + (offset / 360.0f);

        // Keeps the moved stops overlapping [0..1]
        if (stops.Length > 0)
        {
            float first = stops[0].Offset + shift;
            if (first > 1) shift -= MathF.Ceiling(first - 1);

            float last = stops[^1].Offset + shift;
            if (last < 0) shift += MathF.Ceiling(-last);
        }

        _shift = shift;
        OnGradientChanged();
    }

    private void OnGradientStopsChanged(object? sender, NotifyCollectionChangedEventArgs args) => SubscribeStops();

    private void OnGradientStopChanged(object? sender, PropertyChangedEventArgs args) => UpdateStops();

    private void SubscribeStops()
    {
        foreach (GradientStop gradientStop in _subscribedStops)
            gradientStop.PropertyChanged -= OnGradientStopChanged;

        _subscribedStops = [.. GradientStops];

        foreach (GradientStop gradientStop in _subscribedStops)
            gradientStop.PropertyChanged += OnGradientStopChanged;

        UpdateStops();
    }

    private void UpdateStops()
    {
        // OrderBy is stable, so stops with the same offset stay in their order
        _stops = [.. _subscribedStops.Select(x => new Stop(x.Offset, x.Color)).OrderBy(x => x.Offset)];
        OnGradientChanged();
    }

    #endregion

    private readonly record struct Stop(float Offset, Color Color);
}
