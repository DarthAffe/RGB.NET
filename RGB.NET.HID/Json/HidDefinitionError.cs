namespace RGB.NET.HID;

/// <summary>
/// Represents an error found while loading <see cref="HidDeviceDefinitions{TData}"/> from JSON.
/// </summary>
/// <param name="Message">The description of the error.</param>
/// <param name="Source">The file or source name the definitions were loaded from, if known.</param>
/// <param name="Line">The line of the error, starting at 1. 0 if unknown.</param>
/// <param name="Position">The position in the line, starting at 1. 0 if unknown.</param>
public sealed record HidDefinitionError(string Message, string? Source, int Line, int Position)
{
    #region Methods

    /// <summary>
    /// Converts this <see cref="HidDefinitionError"/> to a string in the form "Source(Line,Position): Message".
    /// </summary>
    /// <returns>The string representation of this <see cref="HidDefinitionError"/>.</returns>
    public override string ToString()
    {
        string location = Line > 0 ? $"{Source}({Line},{Position})" : (Source ?? string.Empty);
        return location.Length == 0 ? Message : $"{location}: {Message}";
    }

    #endregion
}
