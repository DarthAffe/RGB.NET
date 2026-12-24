using System;
using System.IO;
using RGB.NET.Layout.Authoring;

namespace RGB.NET.Layout.Tool;

/// <summary>
/// Writes the files the commands and the MCP server create.
/// </summary>
internal static class OutputFile
{
    #region Constants

    /// <summary>
    /// Written before the names of options in messages of the commands, the parameters of the MCP server have no prefix.
    /// </summary>
    public const string COMMAND_OPTION = "--";

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the comparer that tells if two full paths are the same file.
    /// </summary>
    public static StringComparer PathComparer { get; } = OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;

    #endregion

    #region Methods

    /// <summary>
    /// Writes a file and creates its directory.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="text">The content of the file.</param>
    /// <param name="force"><c>true</c> to overwrite an existing file.</param>
    /// <param name="optionPrefix">The prefix of the option named in the message, like <see cref="COMMAND_OPTION"/>.</param>
    /// <returns>The reason the file was not written; <c>null</c> if it was.</returns>
    public static LayoutProblem? Write(string path, string text, bool force, string optionPrefix = "")
    {
        if (!force && File.Exists(path)) return Error($"The file exists already. Use {optionPrefix}force to overwrite it.");

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            File.WriteAllText(path, text);
            return null;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException or UnauthorizedAccessException)
        {
            return Error(ex.Message);
        }

        LayoutProblem Error(string message) => new(LayoutProblemSeverity.Error, message, path, 0, 0);
    }

    #endregion
}
