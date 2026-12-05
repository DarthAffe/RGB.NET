// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

namespace RGB.NET.Layout.Authoring;

/// <summary>
/// Represents a file of the layout guide.
/// </summary>
public sealed class LayoutGuideFile
{
    #region Properties & Fields

    /// <summary>
    /// Gets the topic of the file, like "format".
    /// </summary>
    public string Topic { get; }

    /// <summary>
    /// Gets the path of the file in the skill directory, like "references/format.md".
    /// </summary>
    public string Path { get; }

    /// <summary>
    /// Gets the markdown text of the file.
    /// </summary>
    public string Text { get; }

    #endregion

    #region Constructors

    internal LayoutGuideFile(string topic, string path, string text)
    {
        Topic = topic;
        Path = path;
        Text = text;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    public override string ToString() => Path;

    #endregion
}
