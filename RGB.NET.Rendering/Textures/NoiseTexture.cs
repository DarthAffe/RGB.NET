// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Runtime.Intrinsics;
using RGB.NET.Core;

namespace RGB.NET.Rendering;

/// <inheritdoc cref="AbstractBindable" />
/// <inheritdoc cref="ITexture" />
/// <summary>
/// Represents a texture drawing animated noise through a gradient.
/// </summary>
/// <remarks>
/// The noise is layered in octaves, each twice as fine and half as strong as the one before.
/// Every octave drifts in its own direction, so the pattern changes over time instead of only moving.
/// An area is sampled at its center.
/// </remarks>
public sealed class NoiseTexture : AbstractBindable, ITexture
{
    #region Constants

    /// <summary>
    /// The maximum number of <see cref="Octaves"/>.
    /// </summary>
    public const int MAX_OCTAVES = 8;

    // Sampled in chunks, so the coordinates fit on the stack
    private const int CHUNK_SIZE = 64;

    // Directions spread by the golden angle, so no two octaves drift alike
    private static readonly float[] DRIFT_X = CreateDrift(MathF.Cos);
    private static readonly float[] DRIFT_Y = CreateDrift(MathF.Sin);

    #endregion

    #region Properties & Fields

    private long _lastAdvancedFrame;

    private double _position;

    /// <summary>
    /// Gets the gradient the noise is drawn with.
    /// </summary>
    public IGradient Gradient { get; }

    /// <summary>
    /// Gets or sets the noise drawn by this texture.
    /// </summary>
    public INoise Noise
    {
        get;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            SetProperty(ref field, value);
        }
    }

    /// <summary>
    /// Gets or sets the number of noise cells across the texture, horizontally and vertically. (default: 4)
    /// </summary>
    /// <remarks>
    /// The texture is stretched over the area it is drawn on, so set it to the shape of the area to keep the noise round, for example (11, 3) for a keyboard.
    /// </remarks>
    public Scale Scale
    {
        get;
        set => SetProperty(ref field, value);
    } = new(4);

    /// <summary>
    /// Gets or sets the number of layered octaves in the range [1..<see cref="MAX_OCTAVES"/>]. (default: 3)
    /// </summary>
    /// <remarks>
    /// More octaves add finer detail.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside of the range.</exception>
    public int Octaves
    {
        get;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, MAX_OCTAVES);
            SetProperty(ref field, value);
        }
    } = 3;

    /// <summary>
    /// Gets or sets the speed of the animation in noise cells per second. (default: 0.35)
    /// </summary>
    /// <remarks>
    /// Zero stops it.
    /// </remarks>
    public float Speed
    {
        get;
        set => SetProperty(ref field, value);
    } = 0.35f;

    /// <summary>
    /// Gets or sets the factor the noise is spread over the gradient with. (default: 1.8)
    /// </summary>
    /// <remarks>
    /// 1 uses the noise as it is, higher values reach the ends of the gradient more often.
    /// </remarks>
    public float Contrast
    {
        get;
        set => SetProperty(ref field, value);
    } = 1.8f;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="NoiseTexture" /> class.
    /// </summary>
    /// <param name="gradient">The gradient the noise is drawn with.</param>
    /// <param name="noise">The noise drawn by this texture.</param>
    public NoiseTexture(IGradient gradient, INoise noise)
    {
        ArgumentNullException.ThrowIfNull(gradient);

        this.Gradient = gradient;
        this.Noise = noise;
    }

    #endregion

    #region Methods

    private static float[] CreateDrift(Func<float, float> component)
    {
        float[] drift = new float[MAX_OCTAVES];
        for (int i = 0; i < drift.Length; i++)
            drift[i] = component(0.34f + (i * 2.3999631f));

        return drift;
    }

    /// <inheritdoc />
    /// <remarks>
    /// Moves the noise and advances the gradient, at most once per frame.
    /// </remarks>
    public void Advance(in FrameTime time)
    {
        if (time.FrameNumber == _lastAdvancedFrame) return;
        _lastAdvancedFrame = time.FrameNumber;

        _position += time.Delta.TotalSeconds * Speed;
        Gradient.Advance(time);
    }

    /// <inheritdoc />
    public Color Sample(in Rectangle normalizedArea)
    {
        INoise noise = Noise;
        Scale scale = Scale;
        int octaves = Octaves;
        double position = _position;

        Point center = normalizedArea.Center;
        float x = center.X * scale.Horizontal;
        float y = center.Y * scale.Vertical;

        float sum = 0;
        float amplitudeSum = 0;
        float frequency = 1;
        float amplitude = 0.5f;
        for (int octave = 0; octave < octaves; octave++)
        {
            (int cellX, float driftX) = Split(DRIFT_X[octave] * position);
            (int cellY, float driftY) = Split(DRIFT_Y[octave] * position);
            sum += noise.GetValue(cellX, cellY, (x * frequency) + driftX, (y * frequency) + driftY) * amplitude;
            amplitudeSum += amplitude;
            frequency *= 2;
            amplitude *= 0.5f;
        }

        return Gradient.GetColor(GetOffset(sum, amplitudeSum, Contrast));
    }

    /// <inheritdoc />
    /// <remarks>
    /// The noise of all areas is taken at once and the colors are taken from the gradient at once.
    /// </remarks>
    public void Sample(ReadOnlySpan<Rectangle> normalizedAreas, Span<Color> results)
    {
        if (results.Length < normalizedAreas.Length) throw new ArgumentException("The results are shorter than the areas.", nameof(results));

        INoise noise = Noise;
        Scale scale = Scale;
        int octaves = Octaves;
        float contrast = Contrast;
        double position = _position;
        IGradient gradient = Gradient;

        Span<float> x = stackalloc float[CHUNK_SIZE];
        Span<float> y = stackalloc float[CHUNK_SIZE];
        Span<float> octaveX = stackalloc float[CHUNK_SIZE];
        Span<float> octaveY = stackalloc float[CHUNK_SIZE];
        Span<float> values = stackalloc float[CHUNK_SIZE];
        Span<float> sums = stackalloc float[CHUNK_SIZE];

        for (int start = 0; start < normalizedAreas.Length; start += CHUNK_SIZE)
        {
            int count = Math.Min(CHUNK_SIZE, normalizedAreas.Length - start);
            for (int i = 0; i < count; i++)
            {
                Point center = normalizedAreas[start + i].Center;
                x[i] = center.X * scale.Horizontal;
                y[i] = center.Y * scale.Vertical;
                sums[i] = 0;
            }

            float amplitudeSum = 0;
            float frequency = 1;
            float amplitude = 0.5f;
            for (int octave = 0; octave < octaves; octave++)
            {
                (int cellX, float driftX) = Split(DRIFT_X[octave] * position);
                (int cellY, float driftY) = Split(DRIFT_Y[octave] * position);
                MultiplyAdd(x[..count], frequency, driftX, octaveX);
                MultiplyAdd(y[..count], frequency, driftY, octaveY);
                noise.GetValues(cellX, cellY, octaveX[..count], octaveY[..count], values);
                AddMultiplied(values[..count], amplitude, sums);

                amplitudeSum += amplitude;
                frequency *= 2;
                amplitude *= 0.5f;
            }

            GetOffsets(sums[..count], amplitudeSum, contrast);
            gradient.GetColors(sums[..count], results.Slice(start, count));
        }
    }

    private static (int Cell, float Fraction) Split(double value)
    {
        double floor = Math.Floor(value);
        return (unchecked((int)(long)floor), (float)(value - floor));
    }

    private static float GetOffset(float sum, float amplitudeSum, float contrast) => 0.5f + (((sum / amplitudeSum) - 0.5f) * contrast);

    // The vector loops do the same operations as the scalar ones, so both give the same bits

    private static void MultiplyAdd(ReadOnlySpan<float> source, float factor, float addend, Span<float> target)
    {
        int i = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            Vector256<float> factorVector = Vector256.Create(factor);
            Vector256<float> addendVector = Vector256.Create(addend);
            for (; (i + Vector256<float>.Count) <= source.Length; i += Vector256<float>.Count)
                ((Vector256.Create(source[i..]) * factorVector) + addendVector).CopyTo(target[i..]);
        }

        for (; i < source.Length; i++)
            target[i] = (source[i] * factor) + addend;
    }

    private static void AddMultiplied(ReadOnlySpan<float> source, float factor, Span<float> target)
    {
        int i = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            Vector256<float> factorVector = Vector256.Create(factor);
            for (; (i + Vector256<float>.Count) <= source.Length; i += Vector256<float>.Count)
                (Vector256.Create((ReadOnlySpan<float>)target[i..]) + (Vector256.Create(source[i..]) * factorVector)).CopyTo(target[i..]);
        }

        for (; i < source.Length; i++)
            target[i] += source[i] * factor;
    }

    private static void GetOffsets(Span<float> sums, float amplitudeSum, float contrast)
    {
        int i = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            Vector256<float> amplitudeSumVector = Vector256.Create(amplitudeSum);
            Vector256<float> contrastVector = Vector256.Create(contrast);
            Vector256<float> half = Vector256.Create(0.5f);
            for (; (i + Vector256<float>.Count) <= sums.Length; i += Vector256<float>.Count)
                (half + (((Vector256.Create((ReadOnlySpan<float>)sums[i..]) / amplitudeSumVector) - half) * contrastVector)).CopyTo(sums[i..]);
        }

        for (; i < sums.Length; i++)
            sums[i] = GetOffset(sums[i], amplitudeSum, contrast);
    }

    #endregion
}
