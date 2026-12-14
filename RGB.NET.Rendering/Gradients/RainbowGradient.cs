// ReSharper disable MemberCanBePrivate.Global

using System;
using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <inheritdoc />
/// <summary>
/// Represents a rainbow gradient which circles through all colors of the HUE-color-space.<br />
/// See <see href="http://upload.wikimedia.org/wikipedia/commons/a/ad/HueScale.svg" /> as reference.
/// </summary>
public sealed class RainbowGradient : Gradient
{
    #region Properties & Fields

    private float _startHue;
    /// <summary>
    /// Gets or sets the hue (in degrees) to start from.
    /// </summary>
    public float StartHue
    {
        get => _startHue;
        set
        {
            if (SetProperty(ref _startHue, value))
                OnGradientChanged();
        }
    }

    private float _endHue;
    /// <summary>
    /// Gets or sets the hue (in degrees) to end with.
    /// </summary>
    public float EndHue
    {
        get => _endHue;
        set
        {
            if (SetProperty(ref _endHue, value))
                OnGradientChanged();
        }
    }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="RainbowGradient"/> class.
    /// </summary>
    /// <param name="startHue">The hue (in degrees) to start from.</param>
    /// <param name="endHue">The hue (in degrees) to end with.</param>
    public RainbowGradient(float startHue = 0, float endHue = 360)
    {
        this.StartHue = startHue;
        this.EndHue = endHue;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    public override Color GetColor(float offset)
    {
        float startHue = StartHue;
        return Color.FromHsv(startHue + ((EndHue - startHue) * offset), 1, 1);
    }

    /// <inheritdoc />
    public override void GetColors(ReadOnlySpan<float> offsets, Span<Color> results)
    {
        if (results.Length < offsets.Length) throw new ArgumentException("The results are shorter than the offsets.", nameof(results));

        float startHue = StartHue;
        float range = EndHue - startHue;
        for (int i = 0; i < offsets.Length; i++)
            results[i] = Color.FromHsv(startHue + (range * offsets[i]), 1, 1);
    }

    /// <inheritdoc />
    /// <remarks>
    /// One unit moves both hues by one degree.
    /// Both hues are changed before the events are raised, <see cref="Gradient.GradientChanged"/> is raised once.
    /// </remarks>
    public override void Move(float offset)
    {
        // The hues move the other way, so a positive offset moves the colors to higher offsets
        float oldStartHue = _startHue;
        float oldEndHue = _endHue;
        float startHue = oldStartHue - offset;
        float endHue = oldEndHue - offset;

        float min = Math.Min(startHue, endHue);
        if (min > 360)
        {
            float cycles = MathF.Ceiling((min - 360) / 360) * 360;
            startHue -= cycles;
            endHue -= cycles;
        }

        float max = Math.Max(startHue, endHue);
        if (max < -360)
        {
            float cycles = MathF.Ceiling((-360 - max) / 360) * 360;
            startHue += cycles;
            endHue += cycles;
        }

        _startHue = startHue;
        _endHue = endHue;

        bool isStartChanged = !oldStartHue.Equals(startHue);
        bool isEndChanged = !oldEndHue.Equals(endHue);
        if (isStartChanged) OnPropertyChanged(nameof(StartHue));
        if (isEndChanged) OnPropertyChanged(nameof(EndHue));
        if (isStartChanged || isEndChanged) OnGradientChanged();
    }

    #endregion
}
