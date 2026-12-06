// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Serialization;

namespace RGB.NET.Core;

/// <summary>
/// Represents an angular rotation.
/// </summary>
/// <remarks>
/// The angle is normalized to [0..360[. -90° and 270° are the same rotation.
/// In JSON it is written as number in degrees.
/// </remarks>
[DebuggerDisplay("[{" + nameof(Degrees) + "}°]")]
[JsonConverter(typeof(RotationJsonConverter))]
public readonly record struct Rotation
{
    #region Constants

    private const float FULL_CIRCLE = 360.0f;
    private const float RADIANS_DEGREES_CONVERSION = 180.0f / MathF.PI;
    private const float DEGREES_RADIANS_CONVERSION = MathF.PI / 180.0f;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the angle in degrees.
    /// </summary>
    public float Degrees { get; }

    /// <summary>
    /// Gets the angle in radians.
    /// </summary>
    public float Radians => Degrees * DEGREES_RADIANS_CONVERSION;

    /// <summary>
    /// Gets a bool indicating whether the rotation is > 0.
    /// </summary>
    public bool IsRotated => !Degrees.EqualsInTolerance(0);

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="Rotation"/> class using the provided values.
    /// </summary>
    /// <param name="degrees">The rotation in degrees.</param>
    public Rotation(float degrees)
    {
        float normalized = degrees % FULL_CIRCLE;
        if (normalized < 0) normalized += FULL_CIRCLE;

        // Tiny negative values round to 360 and -0 would print as "-0"
        if ((normalized >= FULL_CIRCLE) || (normalized == 0)) normalized = 0;

        this.Degrees = normalized;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Creates a new Rotation out of the specified degree-angle.
    /// </summary>
    /// <param name="degrees">The angle in degrees.</param>
    /// <returns>The new rotation.</returns>
    public static Rotation FromDegrees(float degrees) => new(degrees);

    /// <summary>
    /// Creates a new Rotation out of the specified radian-angle.
    /// </summary>
    /// <param name="radians">The angle in radians.</param>
    /// <returns>The new rotation.</returns>
    public static Rotation FromRadians(float radians) => new(radians * RADIANS_DEGREES_CONVERSION);

    /// <summary>
    /// Tests whether the specified <see cref="Rotation"/> is equal to this <see cref="Rotation"/> within the specified tolerance.
    /// </summary>
    /// <remarks>
    /// The comparison wraps around. 359.9° is close to 0°.
    /// </remarks>
    /// <param name="other">The rotation to test.</param>
    /// <param name="tolerance">The maximum difference in degrees allowed.</param>
    /// <returns><c>true</c> if <paramref name="other" /> is close to this <see cref="Rotation" />; otherwise, <c>false</c>.</returns>
    public bool IsCloseTo(Rotation other, float tolerance = FloatExtensions.TOLERANCE)
    {
        float difference = MathF.Abs(Degrees - other.Degrees);
        return MathF.Min(difference, FULL_CIRCLE - difference) <= tolerance;
    }

    /// <summary>
    /// Converts the <see cref="Degrees"/> of this <see cref="Rotation"/> to a human-readable string.
    /// </summary>
    /// <returns>A string that contains the <see cref="Degrees"/> of this <see cref="Rotation"/>. For example "[90°]".</returns>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"[{Degrees}°]");

    #endregion

    #region Operators

    /// <summary>
    /// Returns a new <see cref="Rotation"/> representing the addition of the <see cref="Rotation"/> and the provided value.
    /// </summary>
    /// <param name="rotation">The <see cref="Rotation"/>.</param>
    /// <param name="value">The value to add.</param>
    /// <returns>A new <see cref="Rotation"/> representing the addition of the <see cref="Rotation"/> and the provided value.</returns>
    public static Rotation operator +(Rotation rotation, float value) => new(rotation.Degrees + value);

    /// <summary>
    /// Returns a new <see cref="Rotation"/> representing the subtraction of the <see cref="Rotation"/> and the provided value.
    /// </summary>
    /// <param name="rotation">The <see cref="Rotation"/>.</param>
    /// <param name="value">The value to substract.</param>
    /// <returns>A new <see cref="Rotation"/> representing the subtraction of the <see cref="Rotation"/> and the provided value.</returns>
    public static Rotation operator -(Rotation rotation, float value) => new(rotation.Degrees - value);

    /// <summary>
    /// Returns a new <see cref="Rotation"/> representing the multiplication of the <see cref="Rotation"/> and the provided value.
    /// </summary>
    /// <param name="rotation">The <see cref="Rotation"/>.</param>
    /// <param name="value">The value to multiply with.</param>
    /// <returns>A new <see cref="Rotation"/> representing the multiplication of the <see cref="Rotation"/> and the provided value.</returns>
    public static Rotation operator *(Rotation rotation, float value) => new(rotation.Degrees * value);

    /// <summary>
    /// Returns a new <see cref="Rotation"/> representing the division of the <see cref="Rotation"/> and the provided value.
    /// </summary>
    /// <param name="rotation">The <see cref="Rotation"/>.</param>
    /// <param name="value">The value to device with.</param>
    /// <returns>A new <see cref="Rotation"/> representing the division of the <see cref="Rotation"/> and the provided value.</returns>
    public static Rotation operator /(Rotation rotation, float value) => value.EqualsInTolerance(0) ? new Rotation(0) : new Rotation(rotation.Degrees / value);

    /// <summary>
    /// Converts a float to a <see cref="Rotation" />.
    /// </summary>
    /// <param name="rotation">The rotation in degrees to convert.</param>
    public static implicit operator Rotation(float rotation) => new(rotation);

    /// <summary>
    /// Converts <see cref="Rotation" /> to a float representing the rotation in degrees.
    /// </summary>
    /// <param name="rotation">The rotatio to convert.</param>
    public static implicit operator float(Rotation rotation) => rotation.Degrees;

    #endregion
}