using System;
using System.Runtime.InteropServices;

namespace RGB.NET.Devices.Corsair;

/// <summary>
/// Represents the id the iCUE-SDK uses to address a LED (CorsairLedLuid).
/// </summary>
/// <remarks>
/// It consists of the <see cref="CorsairLedGroup"/> and the index inside the group.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
public readonly struct CorsairLedId : IComparable<CorsairLedId>, IEquatable<CorsairLedId>
{
    #region Properties & Fields

    /// <summary>
    /// Gets the raw id.
    /// </summary>
    public readonly uint Id;

    /// <summary>
    /// Gets the group of the LED.
    /// </summary>
    public CorsairLedGroup Group => (CorsairLedGroup)(Id >> 16);

    /// <summary>
    /// Gets the index of the LED inside its group.
    /// </summary>
    public uint Index => Id & 0x0000FFFF;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="CorsairLedId"/> struct.
    /// </summary>
    /// <param name="id">The raw id.</param>
    public CorsairLedId(uint id)
    {
        this.Id = id;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="CorsairLedId"/> struct.
    /// </summary>
    /// <param name="group">The group of the LED.</param>
    /// <param name="id">The keyboard key.</param>
    public CorsairLedId(CorsairLedGroup group, CorsairLedIdKeyboard id)
        : this(group, (int)id)
    { }

    /// <summary>
    /// Initializes a new instance of the <see cref="CorsairLedId"/> struct.
    /// </summary>
    /// <param name="group">The group of the LED.</param>
    /// <param name="index">The index of the LED inside its group.</param>
    public CorsairLedId(CorsairLedGroup group, int index)
    {
        Id = (((uint)group) << 16) | (uint)index;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    public int CompareTo(CorsairLedId other) => Id.CompareTo(other.Id);

    /// <inheritdoc />
    public bool Equals(CorsairLedId other) => Id == other.Id;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is CorsairLedId other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => Id.GetHashCode();

    /// <inheritdoc />
    public override string ToString() => $"{Group}:{Index}";

    /// <summary>
    /// Returns a value that indicates whether two specified <see cref="CorsairLedId"/> are equal.
    /// </summary>
    /// <param name="left">The first id to compare.</param>
    /// <param name="right">The second id to compare.</param>
    /// <returns><c>true</c> if both ids are equal; otherwise, <c>false</c>.</returns>
    public static bool operator ==(CorsairLedId left, CorsairLedId right) => left.Id == right.Id;

    /// <summary>
    /// Returns a value that indicates whether two specified <see cref="CorsairLedId"/> are not equal.
    /// </summary>
    /// <param name="left">The first id to compare.</param>
    /// <param name="right">The second id to compare.</param>
    /// <returns><c>true</c> if both ids are not equal; otherwise, <c>false</c>.</returns>
    public static bool operator !=(CorsairLedId left, CorsairLedId right) => !(left == right);

    /// <summary>
    /// Returns a value that indicates whether the first <see cref="CorsairLedId"/> is smaller than the second one.
    /// </summary>
    /// <param name="left">The first id to compare.</param>
    /// <param name="right">The second id to compare.</param>
    /// <returns><c>true</c> if the first id is smaller; otherwise, <c>false</c>.</returns>
    public static bool operator <(CorsairLedId left, CorsairLedId right) => left.Id < right.Id;

    /// <summary>
    /// Returns a value that indicates whether the first <see cref="CorsairLedId"/> is smaller than or equal to the second one.
    /// </summary>
    /// <param name="left">The first id to compare.</param>
    /// <param name="right">The second id to compare.</param>
    /// <returns><c>true</c> if the first id is smaller or equal; otherwise, <c>false</c>.</returns>
    public static bool operator <=(CorsairLedId left, CorsairLedId right) => left.Id <= right.Id;

    /// <summary>
    /// Returns a value that indicates whether the first <see cref="CorsairLedId"/> is bigger than the second one.
    /// </summary>
    /// <param name="left">The first id to compare.</param>
    /// <param name="right">The second id to compare.</param>
    /// <returns><c>true</c> if the first id is bigger; otherwise, <c>false</c>.</returns>
    public static bool operator >(CorsairLedId left, CorsairLedId right) => left.Id > right.Id;

    /// <summary>
    /// Returns a value that indicates whether the first <see cref="CorsairLedId"/> is bigger than or equal to the second one.
    /// </summary>
    /// <param name="left">The first id to compare.</param>
    /// <param name="right">The second id to compare.</param>
    /// <returns><c>true</c> if the first id is bigger or equal; otherwise, <c>false</c>.</returns>
    public static bool operator >=(CorsairLedId left, CorsairLedId right) => left.Id >= right.Id;

    #endregion
}
