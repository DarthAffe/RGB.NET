using System;
using System.Buffers.Binary;
using System.Collections.Immutable;
using System.IO;
using System.Text;

namespace RGB.NET.Devices.OpenRGB;

/// <summary>
/// Represents a controller as the OpenRGB server describes it.
/// </summary>
/// <param name="Type">The OpenRGB device type.</param>
/// <param name="Name">The name of the controller.</param>
/// <param name="Vendor">The vendor, empty on protocol version 0.</param>
/// <param name="Description">The description.</param>
/// <param name="Version">The version, usually the firmware version.</param>
/// <param name="Serial">The serial number, often empty.</param>
/// <param name="Location">The location, like the HID path, I2C address or IP of the device.</param>
/// <param name="ActiveMode">The index of the active mode.</param>
/// <param name="Modes">The modes.</param>
/// <param name="Zones">The zones. Their LEDs follow each other in <paramref name="LedNames"/>.</param>
/// <param name="LedNames">The names of all LEDs of the controller.</param>
/// <param name="Colors">The current colors of the LEDs, 4 bytes per LED like in an UpdateLeds packet.</param>
internal sealed record OpenRGBControllerData(int Type, string Name, string Vendor, string Description, string Version, string Serial, string Location,
                                             int ActiveMode, ImmutableArray<OpenRGBModeData> Modes, ImmutableArray<OpenRGBZoneData> Zones, ImmutableArray<string> LedNames,
                                             ImmutableArray<byte> Colors)
{
    #region Methods

    /// <summary>
    /// Parses the reply to a RequestControllerData packet.
    /// </summary>
    /// <param name="data">The data of the reply.</param>
    /// <param name="protocolVersion">The protocol version the data was requested with.</param>
    /// <returns>The controller.</returns>
    /// <exception cref="InvalidDataException">The data is incomplete or inconsistent.</exception>
    public static OpenRGBControllerData Parse(ReadOnlySpan<byte> data, uint protocolVersion)
    {
        Reader reader = new(data);

        reader.ReadUInt32(); // Size of the data
        int type = reader.ReadInt32();
        string name = reader.ReadString();
        string vendor = protocolVersion >= 1 ? reader.ReadString() : string.Empty;
        string description = reader.ReadString();
        string version = reader.ReadString();
        string serial = reader.ReadString();
        string location = reader.ReadString();

        int modeCount = reader.ReadUInt16();
        int activeMode = reader.ReadInt32();
        ImmutableArray<OpenRGBModeData>.Builder modes = ImmutableArray.CreateBuilder<OpenRGBModeData>(modeCount);
        for (int i = 0; i < modeCount; i++)
            modes.Add(ReadMode(ref reader, protocolVersion));

        int zoneCount = reader.ReadUInt16();
        ImmutableArray<OpenRGBZoneData>.Builder zones = ImmutableArray.CreateBuilder<OpenRGBZoneData>(zoneCount);
        for (int i = 0; i < zoneCount; i++)
            zones.Add(ReadZone(ref reader, protocolVersion));

        int ledCount = reader.ReadUInt16();
        ImmutableArray<string>.Builder ledNames = ImmutableArray.CreateBuilder<string>(ledCount);
        for (int i = 0; i < ledCount; i++)
        {
            ledNames.Add(reader.ReadString());
            reader.ReadUInt32(); // Value of the LED, only used by the server
        }

        int colorSize = reader.ReadUInt16() * 4;
        int colorStart = reader.Position;
        reader.Skip(colorSize);
        ImmutableArray<byte> colors = [.. reader.Slice(colorStart)];

        return new OpenRGBControllerData(type, name, vendor, description, version, serial, location, activeMode,
                                         modes.MoveToImmutable(), zones.MoveToImmutable(), ledNames.MoveToImmutable(), colors);
    }

    private static OpenRGBModeData ReadMode(ref Reader reader, uint protocolVersion)
    {
        int start = reader.Position;

        string name = reader.ReadString();
        reader.ReadInt32(); // Value
        uint flags = reader.ReadUInt32();
        reader.Skip(2 * sizeof(uint)); // Speed min and max
        if (protocolVersion >= 3)
            reader.Skip(2 * sizeof(uint)); // Brightness min and max
        reader.Skip(3 * sizeof(uint)); // Colors min and max, speed
        if (protocolVersion >= 3)
            reader.Skip(sizeof(uint)); // Brightness
        reader.Skip(2 * sizeof(uint)); // Direction, color mode
        reader.Skip(reader.ReadUInt16() * 4); // Colors

        return new OpenRGBModeData(name, flags, [.. reader.Slice(start)]);
    }

    private static OpenRGBZoneData ReadZone(ref Reader reader, uint protocolVersion)
    {
        string name = reader.ReadString();
        int type = reader.ReadInt32();
        reader.Skip(2 * sizeof(uint)); // LEDs min and max
        int ledCount = reader.ReadCount();

        // The length is a ushort and overflows for large matrices, it only tells whether there is one
        OpenRGBMatrixMap? matrix = null;
        if (reader.ReadUInt16() > 0)
        {
            int height = reader.ReadCount();
            int width = reader.ReadCount();
            if (((long)height * width) > (reader.Remaining / sizeof(uint))) throw new InvalidDataException("The matrix of a zone is larger than the controller data.");

            ImmutableArray<uint>.Builder indices = ImmutableArray.CreateBuilder<uint>(height * width);
            for (int i = 0; i < (height * width); i++)
                indices.Add(reader.ReadUInt32());

            matrix = new OpenRGBMatrixMap(height, width, indices.MoveToImmutable());
        }

        ImmutableArray<OpenRGBSegmentData> segments = [];
        if (protocolVersion >= 4)
        {
            int segmentCount = reader.ReadUInt16();
            ImmutableArray<OpenRGBSegmentData>.Builder builder = ImmutableArray.CreateBuilder<OpenRGBSegmentData>(segmentCount);
            for (int i = 0; i < segmentCount; i++)
                builder.Add(new OpenRGBSegmentData(reader.ReadString(), reader.ReadInt32(), reader.ReadCount(), reader.ReadCount()));

            segments = builder.MoveToImmutable();
        }

        return new OpenRGBZoneData(name, type, ledCount, matrix, segments);
    }

    #endregion

    private ref struct Reader(ReadOnlySpan<byte> data)
    {
        private readonly ReadOnlySpan<byte> _data = data;

        public int Position { get; private set; }

        public readonly int Remaining => _data.Length - Position;

        private ReadOnlySpan<byte> Take(int length)
        {
            if ((length < 0) || (length > Remaining)) throw new InvalidDataException("The controller data ends early.");

            ReadOnlySpan<byte> value = _data.Slice(Position, length);
            Position += length;
            return value;
        }

        public void Skip(int length) => Take(length);

        public readonly ReadOnlySpan<byte> Slice(int start) => _data[start..Position];

        public ushort ReadUInt16() => BinaryPrimitives.ReadUInt16LittleEndian(Take(sizeof(ushort)));

        public uint ReadUInt32() => BinaryPrimitives.ReadUInt32LittleEndian(Take(sizeof(uint)));

        public int ReadInt32() => BinaryPrimitives.ReadInt32LittleEndian(Take(sizeof(int)));

        public int ReadCount()
        {
            uint value = ReadUInt32();
            if (value > int.MaxValue) throw new InvalidDataException($"The controller data contains the invalid count {value}.");

            return (int)value;
        }

        public string ReadString()
        {
            ReadOnlySpan<byte> value = Take(ReadUInt16());

            int end = value.IndexOf((byte)0);
            return Encoding.UTF8.GetString(end >= 0 ? value[..end] : value);
        }
    }
}

/// <summary>
/// Represents a mode of a controller.
/// </summary>
/// <param name="Name">The name of the mode.</param>
/// <param name="Flags">The capabilities of the mode.</param>
/// <param name="Data">The data of the mode as the server sent it, it is sent back to activate it.</param>
internal sealed record OpenRGBModeData(string Name, uint Flags, ImmutableArray<byte> Data);

/// <summary>
/// Represents a zone of a controller.
/// </summary>
/// <param name="Name">The name of the zone.</param>
/// <param name="Type">The OpenRGB zone type.</param>
/// <param name="LedCount">The number of LEDs.</param>
/// <param name="Matrix">The positions of the LEDs if the zone is a matrix.</param>
/// <param name="Segments">The segments the user split the zone into.</param>
internal sealed record OpenRGBZoneData(string Name, int Type, int LedCount, OpenRGBMatrixMap? Matrix, ImmutableArray<OpenRGBSegmentData> Segments);

/// <summary>
/// Represents a segment of a zone.
/// </summary>
/// <param name="Name">The name of the segment.</param>
/// <param name="Type">The OpenRGB zone type of the segment.</param>
/// <param name="Start">The index of the first LED in the zone.</param>
/// <param name="LedCount">The number of LEDs.</param>
internal sealed record OpenRGBSegmentData(string Name, int Type, int Start, int LedCount);

/// <summary>
/// Represents the positions of the LEDs of a matrix zone.
/// </summary>
/// <param name="Height">The number of rows.</param>
/// <param name="Width">The number of columns.</param>
/// <param name="Indices">The index of the LED in the zone for every cell row by row, <see cref="uint.MaxValue"/> for empty cells.</param>
internal sealed record OpenRGBMatrixMap(int Height, int Width, ImmutableArray<uint> Indices)
{
    /// <summary>
    /// The index of empty cells.
    /// </summary>
    public const uint EMPTY = uint.MaxValue;
}
