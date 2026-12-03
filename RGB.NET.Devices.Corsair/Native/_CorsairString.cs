#pragma warning disable IDE1006 // Naming Styles
// ReSharper disable InconsistentNaming

using System;
using System.Runtime.CompilerServices;
using System.Text;

namespace RGB.NET.Devices.Corsair.Native;

/// <summary>
/// iCUE-SDK: a null terminated UTF-8 string of medium length, like the device id, serial and model.
/// </summary>
[InlineArray(_CUESDK.CORSAIR_STRING_SIZE_M)]
internal struct _CorsairString
{
    #region Properties & Fields

    private byte _element;

    #endregion

    #region Methods

    /// <summary>
    /// Creates the null terminated UTF-8 string of the specified value.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The native string.</returns>
    /// <exception cref="ArgumentException">The value doesn't fit.</exception>
    internal static _CorsairString From(string value)
    {
        _CorsairString result = default;
        Span<byte> buffer = result;

        // the last byte stays 0 as the terminator
        if (Encoding.UTF8.GetByteCount(value) >= buffer.Length) throw new ArgumentException($"'{value}' is longer than {buffer.Length - 1} bytes.", nameof(value));
        Encoding.UTF8.GetBytes(value, buffer);

        return result;
    }

    /// <inheritdoc />
    public override readonly string ToString()
    {
        ReadOnlySpan<byte> value = this;
        int length = value.IndexOf((byte)0);
        return Encoding.UTF8.GetString(length < 0 ? value : value[..length]);
    }

    #endregion
}
