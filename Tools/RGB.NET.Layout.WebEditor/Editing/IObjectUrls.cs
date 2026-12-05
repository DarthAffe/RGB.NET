using System;
using System.Threading.Tasks;

namespace RGB.NET.Layout.WebEditor.Editing;

/// <summary>
/// Represents the URLs the browser shows opened images from.
/// </summary>
public interface IObjectUrls
{
    /// <summary>
    /// Creates a URL for an image.
    /// </summary>
    /// <param name="content">The content of the image file.</param>
    /// <param name="type">The MIME type of the image.</param>
    /// <returns>The URL.</returns>
    ValueTask<string> CreateAsync(ReadOnlyMemory<byte> content, string type);

    /// <summary>
    /// Releases a URL that is not used anymore.
    /// </summary>
    /// <param name="url">The URL.</param>
    ValueTask RevokeAsync(string url);
}
