using System;
using System.Collections.Generic;
using System.Linq;

namespace RGB.NET.Layout.WebEditor.Editing;

/// <summary>
/// Represents the images opened in the editor, found by the paths the layouts use.
/// </summary>
/// <remarks>
/// Browsers only tell the names of opened files, so a path is found by its whole path first and then by its file name.
/// Paths ignore the case and '\' is the same as '/', like in layouts made on Windows.
/// </remarks>
public sealed class ImageLibrary
{
    #region Properties & Fields

    private readonly Dictionary<string, string> _byPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _byName = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the number of images.
    /// </summary>
    public int Count => _byPath.Count;

    /// <summary>
    /// Gets the paths of the images.
    /// </summary>
    public IEnumerable<string> Paths => _byPath.Keys.Order(StringComparer.OrdinalIgnoreCase);

    #endregion

    #region Methods

    /// <summary>
    /// Adds an image.
    /// </summary>
    /// <param name="path">The name or relative path of the image file.</param>
    /// <param name="url">The URL the image is shown from.</param>
    /// <returns>The URL of the image with the same path that is replaced, <c>null</c> if there was none.</returns>
    public string? Add(string path, string url)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(url);

        path = Normalize(path);
        _byPath.TryGetValue(path, out string? replaced);
        _byPath[path] = url;

        // The last image of a name wins, like the last opened file
        _byName[GetName(path)] = url;
        return replaced;
    }

    /// <summary>
    /// Gets the URL of an image used by a layout.
    /// </summary>
    /// <param name="path">The path of the image in the layout.</param>
    /// <returns>The URL, <c>null</c> if the image is not opened.</returns>
    public string? Resolve(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;

        path = Normalize(path);
        if (_byPath.TryGetValue(path, out string? url)) return url;

        return _byName.GetValueOrDefault(GetName(path));
    }

    /// <summary>
    /// Removes every image.
    /// </summary>
    /// <returns>The URLs of the removed images.</returns>
    public IReadOnlyList<string> Clear()
    {
        List<string> urls = [.. _byPath.Values.Distinct(StringComparer.Ordinal)];
        _byPath.Clear();
        _byName.Clear();
        return urls;
    }

    // "./Images\Key.png" is "Images/Key.png"
    private static string Normalize(string path)
    {
        string normalized = path.Replace('\\', '/');
        while (normalized.StartsWith("./", StringComparison.Ordinal))
            normalized = normalized[2..];

        return normalized.TrimStart('/');
    }

    private static string GetName(string path) => path[(path.LastIndexOf('/') + 1)..];

    #endregion
}
