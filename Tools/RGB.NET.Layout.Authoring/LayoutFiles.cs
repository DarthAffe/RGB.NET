// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Diagnostics.CodeAnalysis;

namespace RGB.NET.Layout.Authoring;

/// <summary>
/// Loads layout files and tells their format.
/// </summary>
public static class LayoutFiles
{
    #region Methods

    /// <summary>
    /// Tries to load a layout from the specified file.
    /// </summary>
    /// <param name="path">The path to the layout file.</param>
    /// <param name="layout">The loaded layout if loading succeeded; otherwise <c>null</c>.</param>
    /// <param name="error">The reason loading failed; otherwise <c>null</c>.</param>
    /// <param name="isXml"><c>true</c> if the file is in the deprecated XML format; otherwise, <c>false</c>.</param>
    /// <returns><c>true</c> if the layout was loaded; otherwise, <c>false</c>.</returns>
    public static bool TryLoad(string path, [NotNullWhen(true)] out DeviceLayout? layout, [NotNullWhen(false)] out LayoutError? error, out bool isXml)
    {
        ArgumentNullException.ThrowIfNull(path);

        return DeviceLayoutSerializer.TryLoad(path, out layout, out error, out isXml);
    }

    /// <summary>
    /// Loads a layout from the specified content.
    /// </summary>
    /// <param name="content">The content of the layout file, JSON or the deprecated XML.</param>
    /// <param name="source">The file or source name used in errors.</param>
    /// <param name="isXml"><c>true</c> if the content is in the deprecated XML format; otherwise, <c>false</c>.</param>
    /// <returns>The loaded layout.</returns>
    /// <exception cref="LayoutException">The content is not a valid layout.</exception>
    public static DeviceLayout Load(ReadOnlyMemory<byte> content, string? source, out bool isXml)
        => DeviceLayoutSerializer.Load(content, source, null, out isXml);

    #endregion
}
