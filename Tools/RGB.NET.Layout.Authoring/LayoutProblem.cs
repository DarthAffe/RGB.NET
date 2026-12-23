// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using RGB.NET.Core;

namespace RGB.NET.Layout.Authoring;

/// <summary>
/// Represents how bad a <see cref="LayoutProblem"/> is.
/// </summary>
public enum LayoutProblemSeverity
{
    /// <summary>
    /// The layout works, but probably not as intended.
    /// </summary>
    Warning,

    /// <summary>
    /// The layout cannot be loaded.
    /// </summary>
    Error
}

/// <summary>
/// Represents what a <see cref="LayoutProblem"/> is about.
/// </summary>
public enum LayoutProblemKind
{
    /// <summary>
    /// The file cannot be read or loaded.
    /// </summary>
    Load,

    /// <summary>
    /// The id of a LED is no <see cref="LedId"/> of this version of RGB.NET.
    /// </summary>
    UnknownLed,

    /// <summary>
    /// A LED is defined more than once.
    /// </summary>
    DuplicateLed,

    /// <summary>
    /// A LED has no width or height.
    /// </summary>
    NoSize,

    /// <summary>
    /// The shape path of the device or a LED is not valid.
    /// </summary>
    InvalidShape,

    /// <summary>
    /// A LED is outside of the device.
    /// </summary>
    OutsideDevice,

    /// <summary>
    /// A LED overlaps another one.
    /// </summary>
    Overlap,

    /// <summary>
    /// An image does not exist or is not looked up because of its absolute path.
    /// </summary>
    MissingImage,

    /// <summary>
    /// Something of an imported file could not be taken over as it is.
    /// </summary>
    Import
}

/// <summary>
/// Represents a problem found in a layout file.
/// </summary>
/// <param name="Severity">How bad the problem is.</param>
/// <param name="Message">What is wrong.</param>
/// <param name="Source">The file or source name of the layout.</param>
/// <param name="Line">The line of the problem, starting at 1. 0 if it is not known.</param>
/// <param name="Position">The position of the problem in the line, starting at 1. 0 if it is not known.</param>
public sealed record LayoutProblem(LayoutProblemSeverity Severity, string Message, string? Source, int Line, int Position)
{
    #region Properties & Fields

    /// <summary>
    /// Gets what the problem is about.
    /// </summary>
    public LayoutProblemKind Kind { get; init; }

    /// <summary>
    /// Gets the id of the LED the problem is about, if there is one.
    /// </summary>
    public string? Led { get; init; }

    /// <summary>
    /// Gets the variant the problem is in, <see cref="KeyboardLayoutType.Unknown"/> for the layout itself.
    /// </summary>
    public KeyboardLayoutType Variant { get; init; }

    #endregion

    #region Methods

    /// <summary>
    /// Formats the problem like a compiler message: "file(line,position): error: message".
    /// </summary>
    /// <returns>The formatted problem.</returns>
    public override string ToString()
    {
        string severity = Severity == LayoutProblemSeverity.Error ? "error" : "warning";
        if (Source == null) return $"{severity}: {Message}";

        string location = Line > 0 ? $"({Line},{Position})" : string.Empty;
        return $"{Source}{location}: {severity}: {Message}";
    }

    #endregion
}
