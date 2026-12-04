// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml;

namespace RGB.NET.Layout;

/// <summary>
/// Loads and saves <see cref="DeviceLayout"/>s as layout files.
/// </summary>
public static class DeviceLayoutSerializer
{
    #region Constants

    private static ReadOnlySpan<byte> BOM => [0xEF, 0xBB, 0xBF];

    private static readonly XmlReaderSettings READER_SETTINGS = new()
    {
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        IgnoreWhitespace = true,
        DtdProcessing = DtdProcessing.Prohibit
    };

    #endregion

    #region Methods

    /// <summary>
    /// Loads a <see cref="DeviceLayout"/> from the specified file.
    /// </summary>
    /// <remarks>
    /// JSON layouts and the deprecated XML layouts are read, the format is detected from the content.
    /// </remarks>
    /// <param name="path">The path to the layout file.</param>
    /// <returns>The loaded layout.</returns>
    /// <exception cref="LayoutException">The file is not a valid layout. The error contains the file, line and position.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static DeviceLayout Load(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        return Load(path, out _);
    }

    internal static DeviceLayout Load(string path, out bool isXml)
    {
        using FileStream stream = File.OpenRead(path);
        return Load(stream, path, out isXml);
    }

    /// <summary>
    /// Loads a <see cref="DeviceLayout"/> from the specified stream.
    /// </summary>
    /// <remarks>
    /// JSON layouts and the deprecated XML layouts are read, the format is detected from the content.
    /// </remarks>
    /// <param name="stream">The stream containing the layout.</param>
    /// <param name="sourceName">The file or source name used in errors.</param>
    /// <returns>The loaded layout.</returns>
    /// <exception cref="LayoutException">The stream does not contain a valid layout. The error contains the line and position.</exception>
    public static DeviceLayout Load(Stream stream, string? sourceName = null)
    {
        ArgumentNullException.ThrowIfNull(stream);

        return Load(stream, sourceName, out _);
    }

    private static DeviceLayout Load(Stream stream, string? sourceName, out bool isXml)
    {
        using MemoryStream content = new();
        stream.CopyTo(content);

        return Load(content.GetBuffer().AsMemory(0, (int)content.Length), sourceName, null, out isXml);
    }

    /// <summary>
    /// Loads a <see cref="DeviceLayout"/> from the specified content.
    /// </summary>
    /// <param name="data">The content of the layout file.</param>
    /// <param name="sourceName">The file or source name used in errors.</param>
    /// <param name="locations">Collects where the properties and LEDs of a JSON layout are written, if not <c>null</c>.</param>
    /// <param name="isXml"><c>true</c> if the layout is in the deprecated XML format; otherwise, <c>false</c>.</param>
    /// <returns>The loaded layout.</returns>
    /// <exception cref="LayoutException">The content is not a valid layout.</exception>
    internal static DeviceLayout Load(ReadOnlyMemory<byte> data, string? sourceName, LayoutLocations? locations, out bool isXml)
    {
        isXml = IsXml(data.Span);
        if (!isXml) return DeviceLayoutJsonReader.Read(data, sourceName, locations);

        try
        {
            using MemoryStream content = MemoryMarshal.TryGetArray(data, out ArraySegment<byte> segment)
                                             ? new MemoryStream(segment.Array!, segment.Offset, segment.Count, false)
                                             : new MemoryStream(data.ToArray(), false);
            using XmlReader reader = XmlReader.Create(content, READER_SETTINGS);
            return new DeviceLayoutXmlReader(reader, sourceName).Read();
        }
        catch (XmlException ex)
        {
            throw new LayoutException(new LayoutError(ex.Message, sourceName, ex.LineNumber, ex.LinePosition), ex);
        }
    }

    /// <summary>
    /// Tries to load a <see cref="DeviceLayout"/> from the specified file.
    /// </summary>
    /// <remarks>
    /// JSON layouts and the deprecated XML layouts are read, the format is detected from the content.
    /// </remarks>
    /// <param name="path">The path to the layout file.</param>
    /// <param name="layout">The loaded layout if loading succeeded; otherwise <c>null</c>.</param>
    /// <param name="error">The reason loading failed, for example a missing file or the line of an invalid value; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> if the layout was loaded; otherwise, <c>false</c>.</returns>
    public static bool TryLoad(string path, [NotNullWhen(true)] out DeviceLayout? layout, [NotNullWhen(false)] out LayoutError? error)
    {
        ArgumentNullException.ThrowIfNull(path);

        return TryLoad(path, out layout, out error, out _);
    }

    internal static bool TryLoad(string path, [NotNullWhen(true)] out DeviceLayout? layout, [NotNullWhen(false)] out LayoutError? error, out bool isXml)
    {
        layout = null;
        isXml = false;
        try
        {
            layout = Load(path, out isXml);
            error = null;
            return true;
        }
        catch (LayoutException ex)
        {
            error = ex.Error;
        }
        catch (IOException ex)
        {
            error = new LayoutError(ex.Message, path, 0, 0);
        }
        catch (UnauthorizedAccessException ex)
        {
            error = new LayoutError(ex.Message, path, 0, 0);
        }

        return false;
    }

    /// <summary>
    /// Saves a <see cref="DeviceLayout"/> as a JSON layout to the specified file.
    /// </summary>
    /// <remarks>
    /// An existing file is overwritten. Nothing is written if the layout cannot be saved.
    /// <inheritdoc cref="Save(DeviceLayout, Stream)" path="/remarks/para"/>
    /// </remarks>
    /// <param name="layout">The layout to save.</param>
    /// <param name="path">The path to the layout file.</param>
    /// <exception cref="ArgumentException">The layout contains a value a layout file cannot hold, for example a LED id that is used twice or a size that is not a finite number.</exception>
    /// <exception cref="NotSupportedException">The custom data of the layout or of a LED is not a <see cref="System.Text.Json.JsonElement"/> or an <see cref="System.Xml.Linq.XElement"/>.</exception>
    /// <exception cref="IOException">The file cannot be written.</exception>
    public static void Save(DeviceLayout layout, string path)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(path);

        File.WriteAllBytes(path, Encoding.UTF8.GetBytes(DeviceLayoutJsonWriter.Write(layout)));
    }

    /// <summary>
    /// Saves a <see cref="DeviceLayout"/> as a JSON layout to the specified stream.
    /// </summary>
    /// <remarks>
    /// The stream is left open.
    /// <para>
    /// LEDs that follow each other on a line are written as rows and columns, lengths are written in units where that is exact.
    /// Loading the layout again gives exactly the same values with a few exceptions: <see cref="DeviceLayout.Source"/> is not saved,
    /// a custom shape without <see cref="LedLayout.ShapeData"/> is saved as a rectangle and removed LEDs of a variant that change nothing are left out.
    /// Custom data that is an <see cref="System.Xml.Linq.XElement"/> is converted: attributes and child elements become properties,
    /// repeated elements an array and an element with only text a string. It is loaded as a <see cref="System.Text.Json.JsonElement"/>.
    /// </para>
    /// </remarks>
    /// <param name="layout">The layout to save.</param>
    /// <param name="stream">The stream to save to.</param>
    /// <exception cref="ArgumentException">The layout contains a value a layout file cannot hold, for example a LED id that is used twice or a size that is not a finite number.</exception>
    /// <exception cref="NotSupportedException">The custom data of the layout or of a LED is not a <see cref="System.Text.Json.JsonElement"/> or an <see cref="System.Xml.Linq.XElement"/>.</exception>
    public static void Save(DeviceLayout layout, Stream stream)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(stream);

        stream.Write(Encoding.UTF8.GetBytes(DeviceLayoutJsonWriter.Write(layout)));
    }

    // XML layouts start with '<', everything else is read as JSON, which allows comments before the object
    private static bool IsXml(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith(BOM)) data = data[BOM.Length..];

        int start = data.IndexOfAnyExcept(" \t\r\n"u8);
        return (start >= 0) && (data[start] == '<');
    }

    #endregion
}
