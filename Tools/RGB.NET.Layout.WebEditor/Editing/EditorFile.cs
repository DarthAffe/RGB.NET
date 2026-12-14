using System;
using System.IO;
using System.Text;
using RGB.NET.Layout.Authoring;

namespace RGB.NET.Layout.WebEditor.Editing;

/// <summary>
/// Represents what an opened file is.
/// </summary>
public enum EditorFileKind
{
    /// <summary>
    /// Nothing the editor can open.
    /// </summary>
    Unknown,

    /// <summary>
    /// A layout in the JSON format.
    /// </summary>
    Json,

    /// <summary>
    /// A layout in the deprecated XML format.
    /// </summary>
    Xml,

    /// <summary>
    /// A keyboard of keyboard-layout-editor.com.
    /// </summary>
    Kle,

    /// <summary>
    /// An image the layouts can refer to.
    /// </summary>
    Image
}

/// <summary>
/// Represents a file opened in the editor.
/// </summary>
/// <param name="Name">The name of the file, a relative path if it is known.</param>
/// <param name="Content">The content of the file.</param>
public sealed record EditorFile(string Name, ReadOnlyMemory<byte> Content)
{
    #region Constants

    private static ReadOnlySpan<byte> BOM => [0xEF, 0xBB, 0xBF];
    private static ReadOnlySpan<byte> PNG => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static ReadOnlySpan<byte> JPEG => [0xFF, 0xD8, 0xFF];

    #endregion

    #region Methods

    /// <summary>
    /// Gets what the file is, told by its content. Only SVG images are told by their extension, they would be XML otherwise.
    /// </summary>
    /// <returns>The kind of the file.</returns>
    public EditorFileKind GetKind()
    {
        if (GetImageType() != null) return EditorFileKind.Image;

        string text = GetText();
        int start = text.AsSpan().IndexOfAnyExcept(" \t\r\n");
        if (start < 0) return EditorFileKind.Unknown;

        // KLE first, its raw data can start with an object like a JSON layout
        char first = text[start];
        if (first == '<') return EditorFileKind.Xml;
        if ((first == '[') || KleImporter.IsKle(text)) return EditorFileKind.Kle;
        if (first is '{' or '/') return EditorFileKind.Json;

        return EditorFileKind.Unknown;
    }

    /// <summary>
    /// Gets the MIME type of the image.
    /// </summary>
    /// <returns>The type, <c>null</c> if the file is no image.</returns>
    public string? GetImageType()
    {
        ReadOnlySpan<byte> content = Content.Span;
        if (content.StartsWith(PNG)) return "image/png";
        if (content.StartsWith(JPEG)) return "image/jpeg";
        if (content.StartsWith("GIF87a"u8) || content.StartsWith("GIF89a"u8)) return "image/gif";
        if ((content.Length >= 12) && content.StartsWith("RIFF"u8) && content[8..12].SequenceEqual("WEBP"u8)) return "image/webp";
        if (content.StartsWith("BM"u8)) return "image/bmp";

        return string.Equals(Path.GetExtension(Name), ".svg", StringComparison.OrdinalIgnoreCase) ? "image/svg+xml" : null;
    }

    /// <summary>
    /// Gets the content as text.
    /// </summary>
    /// <returns>The content, read as UTF-8.</returns>
    public string GetText()
    {
        ReadOnlySpan<byte> content = Content.Span;
        if (content.StartsWith(BOM)) content = content[3..];

        return Encoding.UTF8.GetString(content);
    }

    #endregion
}
