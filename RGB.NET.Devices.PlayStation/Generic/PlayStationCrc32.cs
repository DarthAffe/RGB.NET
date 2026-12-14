using System;
using System.Buffers.Binary;

namespace RGB.NET.Devices.PlayStation;

/// <summary>
/// Contains the CRC-32 the bluetooth reports of the controllers end with.
/// </summary>
/// <remarks>
/// It is the standard CRC-32 (zlib) over a seed byte and the report, like crc32_le in the hid-playstation driver of Linux.
/// The controllers drop reports with a wrong CRC without an error.
/// </remarks>
internal static class PlayStationCrc32
{
    #region Constants

    // 0xA1 for input, 0xA2 for output and 0xA3 for feature reports
    private const byte OUTPUT_REPORT_SEED = 0xA2;

    private const uint POLYNOMIAL = 0xEDB88320;

    private static readonly uint[] TABLE = CreateTable();

    #endregion

    #region Methods

    private static uint[] CreateTable()
    {
        uint[] table = new uint[256];
        for (uint i = 0; i < table.Length; i++)
        {
            uint value = i;
            for (int bit = 0; bit < 8; bit++)
                value = ((value & 1) != 0) ? (POLYNOMIAL ^ (value >> 1)) : (value >> 1);

            table[i] = value;
        }

        return table;
    }

    /// <summary>
    /// Computes the CRC-32 of the specified data.
    /// </summary>
    /// <param name="data">The data.</param>
    /// <returns>The CRC-32.</returns>
    internal static uint Compute(ReadOnlySpan<byte> data) => ~Append(0xFFFFFFFF, data);

    /// <summary>
    /// Writes the CRC-32 of the specified output report into its last 4 bytes, little-endian.
    /// </summary>
    /// <param name="report">The report, starting with the report id.</param>
    internal static void Seal(Span<byte> report)
    {
        uint crc = Append(0xFFFFFFFF, [OUTPUT_REPORT_SEED]);
        crc = ~Append(crc, report[..^4]);

        BinaryPrimitives.WriteUInt32LittleEndian(report[^4..], crc);
    }

    private static uint Append(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (byte value in data)
            crc = (crc >> 8) ^ TABLE[(crc ^ value) & 0xFF];

        return crc;
    }

    #endregion
}
