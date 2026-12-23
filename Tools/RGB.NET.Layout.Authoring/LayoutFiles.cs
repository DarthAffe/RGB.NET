// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Diagnostics.CodeAnalysis;

namespace RGB.NET.Layout.Authoring;

/// <summary>
/// Loads layout files and tells their format, content and name.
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

    /// <summary>
    /// Gets the content of the JSON layout file a layout is saved as.
    /// </summary>
    /// <param name="layout">The layout.</param>
    /// <returns>The content of the file.</returns>
    /// <exception cref="ArgumentException">The layout contains a value a layout file cannot hold.</exception>
    /// <exception cref="NotSupportedException">The custom data of the layout or of a LED cannot be saved.</exception>
    public static string ToText(DeviceLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);

        return DeviceLayoutJsonWriter.Write(layout);
    }

    /// <summary>
    /// Gets the name of the layout file of a model, like the <see cref="FileSystemLayoutResolver"/> looks for it.
    /// </summary>
    /// <param name="model">The model of the device.</param>
    /// <returns>The file name: the model with characters that are not allowed in file names replaced with '-', and ".json".</returns>
    public static string GetFileName(string model)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(model);

        return FileSystemLayoutResolver.ToFileName(model) + ".json";
    }

    #endregion
}
