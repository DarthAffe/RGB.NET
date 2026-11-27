// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Xml;

namespace RGB.NET.Layout;

/// <summary>
/// Loads <see cref="DeviceLayout"/>s from layout files.
/// </summary>
public static class DeviceLayoutSerializer
{
    #region Constants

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
    /// <param name="path">The path to the layout file.</param>
    /// <returns>The loaded layout.</returns>
    /// <exception cref="LayoutException">The file isn't a valid layout. The error contains the file, line and position.</exception>
    /// <exception cref="IOException">The file can't be read.</exception>
    public static DeviceLayout Load(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        using FileStream stream = File.OpenRead(path);
        return Load(stream, path);
    }

    /// <summary>
    /// Loads a <see cref="DeviceLayout"/> from the specified stream.
    /// </summary>
    /// <param name="stream">The stream containing the layout.</param>
    /// <param name="sourceName">The file or source name used in errors.</param>
    /// <returns>The loaded layout.</returns>
    /// <exception cref="LayoutException">The stream doesn't contain a valid layout. The error contains the line and position.</exception>
    public static DeviceLayout Load(Stream stream, string? sourceName = null)
    {
        ArgumentNullException.ThrowIfNull(stream);

        try
        {
            using XmlReader reader = XmlReader.Create(stream, READER_SETTINGS);
            return new DeviceLayoutReader(reader, sourceName).Read();
        }
        catch (XmlException ex)
        {
            throw new LayoutException(new LayoutError(ex.Message, sourceName, ex.LineNumber, ex.LinePosition), ex);
        }
    }

    /// <summary>
    /// Tries to load a <see cref="DeviceLayout"/> from the specified file.
    /// </summary>
    /// <param name="path">The path to the layout file.</param>
    /// <param name="layout">The loaded layout if loading succeeded; otherwise <c>null</c>.</param>
    /// <param name="error">The reason loading failed, for example a missing file or the line of an invalid value; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> if the layout was loaded; otherwise, <c>false</c>.</returns>
    public static bool TryLoad(string path, [NotNullWhen(true)] out DeviceLayout? layout, [NotNullWhen(false)] out LayoutError? error)
    {
        ArgumentNullException.ThrowIfNull(path);

        layout = null;
        try
        {
            layout = Load(path);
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

    #endregion
}
