using System;

namespace RGB.NET.Devices.LIFX;

/// <summary>
/// Represents the serial number of a LIFX-device, the MAC address it is addressed by.
/// </summary>
/// <param name="Value">The six bytes of the serial number in the order they are sent, the first one in the lowest byte.</param>
internal readonly record struct LifxSerial(ulong Value)
{
    #region Constants

    /// <summary>
    /// The number of bytes of a serial number.
    /// </summary>
    internal const int SIZE = 6;

    /// <summary>
    /// The size of the target field of the header, the serial number padded with two zeros.
    /// </summary>
    internal const int TARGET_SIZE = 8;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets a bool indicating whether this is the target addressing all devices.
    /// </summary>
    internal bool IsAll => Value == 0;

    #endregion

    #region Methods

    /// <summary>
    /// Reads a serial number from the target field of a header.
    /// </summary>
    /// <param name="source">The target field, at least <see cref="SIZE"/> bytes.</param>
    /// <returns>The serial number.</returns>
    internal static LifxSerial Read(ReadOnlySpan<byte> source)
    {
        ulong value = 0;
        for (int i = 0; i < SIZE; i++)
            value |= (ulong)source[i] << (8 * i);

        return new LifxSerial(value);
    }

    /// <summary>
    /// Writes the serial number into the target field of a header.
    /// </summary>
    /// <param name="destination">The target field, at least <see cref="TARGET_SIZE"/> bytes.</param>
    internal void Write(Span<byte> destination)
    {
        for (int i = 0; i < SIZE; i++)
            destination[i] = (byte)(Value >> (8 * i));

        destination[SIZE..TARGET_SIZE].Clear();
    }

    /// <summary>
    /// Gets the serial number as 12 lowercase hex digits, like "d073d5001337".
    /// </summary>
    /// <returns>The serial number.</returns>
    public override string ToString()
    {
        Span<byte> bytes = stackalloc byte[TARGET_SIZE];
        Write(bytes);
        return Convert.ToHexStringLower(bytes[..SIZE]);
    }

    #endregion
}
