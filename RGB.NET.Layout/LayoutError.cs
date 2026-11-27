namespace RGB.NET.Layout;

/// <summary>
/// Represents an error found while loading a <see cref="DeviceLayout"/>.
/// </summary>
/// <param name="Message">The description of the error.</param>
/// <param name="Source">The file or source name the layout was loaded from, if known.</param>
/// <param name="Line">The line of the error, starting at 1. 0 if unknown.</param>
/// <param name="Position">The position in the line, starting at 1. 0 if unknown.</param>
public sealed record LayoutError(string Message, string? Source, int Line, int Position)
{
    #region Methods

    /// <summary>
    /// Converts this <see cref="LayoutError"/> to a string in the form "Source(Line,Position): Message".
    /// </summary>
    /// <returns>The string representation of this <see cref="LayoutError"/>.</returns>
    public override string ToString()
    {
        string location = Line > 0 ? $"{Source}({Line},{Position})" : (Source ?? string.Empty);
        return location.Length == 0 ? Message : $"{location}: {Message}";
    }

    #endregion
}
