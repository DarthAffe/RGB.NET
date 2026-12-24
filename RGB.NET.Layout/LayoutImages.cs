using System;
using System.Collections.Immutable;
using System.Linq;

namespace RGB.NET.Layout;

/// <summary>
/// Compares the images of layouts, variants and LEDs.
/// </summary>
internal static class LayoutImages
{
    #region Methods

    /// <summary>
    /// Checks if the image and the images by name are the same.
    /// </summary>
    internal static bool AreSame(string? image, ImmutableDictionary<string, string> images, string? otherImage, ImmutableDictionary<string, string> otherImages)
        => string.Equals(image, otherImage, StringComparison.Ordinal)
        && (images.Count == otherImages.Count)
        && images.All(x => otherImages.TryGetValue(x.Key, out string? path) && string.Equals(x.Value, path, StringComparison.Ordinal));

    #endregion
}
