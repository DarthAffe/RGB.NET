using System;
using System.Buffers.Binary;
using RGB.NET.Core;

namespace RGB.NET.Devices.LIFX;

/// <summary>
/// Contains the conversion of colors into the HSBK values of the LIFX LAN protocol.
/// </summary>
/// <remarks>
/// Hue, saturation, brightness and kelvin are 16 bit each. The hue maps 0 to 360 degrees onto 0 to 65535, saturation and brightness map 0 to 1.
/// </remarks>
internal static class LifxColor
{
    #region Constants

    /// <summary>
    /// The size of a color in a message.
    /// </summary>
    internal const int SIZE = 8;

    /// <summary>
    /// The color temperature of white, the white point of sRGB.
    /// </summary>
    internal const ushort KELVIN = 6500;

    #endregion

    #region Methods

    /// <summary>
    /// Writes a color as HSBK value.
    /// </summary>
    /// <param name="destination">The span to write to, at least <see cref="SIZE"/> bytes.</param>
    /// <param name="color">The color.</param>
    /// <param name="kelvin">The color temperature the device uses for white.</param>
    internal static void Write(Span<byte> destination, Color color, ushort kelvin = KELVIN)
    {
        (float hue, float saturation, float value) = color.Hsv;

        BinaryPrimitives.WriteUInt16LittleEndian(destination, GetHue(hue));
        BinaryPrimitives.WriteUInt16LittleEndian(destination[2..], GetValue(saturation));
        BinaryPrimitives.WriteUInt16LittleEndian(destination[4..], GetValue(value));
        BinaryPrimitives.WriteUInt16LittleEndian(destination[6..], kelvin);
    }

    /// <summary>
    /// Gets the 16 bit hue of the specified hue in degrees.
    /// </summary>
    /// <param name="hue">The hue from 0 to 360.</param>
    /// <returns>The hue as it is sent.</returns>
    internal static ushort GetHue(float hue)
    {
        if (!(hue > 0)) return 0;

        // As described in the LAN protocol, 360 degrees wrap around to 0
        return (ushort)((long)Math.Round((0x10000 * (double)hue) / 360.0) % 0x10000);
    }

    /// <summary>
    /// Gets the 16 bit value of the specified saturation or brightness.
    /// </summary>
    /// <param name="value">The value from 0 to 1.</param>
    /// <returns>The value as it is sent.</returns>
    internal static ushort GetValue(float value)
    {
        if (!(value > 0)) return 0;
        if (value >= 1) return ushort.MaxValue;

        return (ushort)Math.Round(ushort.MaxValue * (double)value);
    }

    #endregion
}
