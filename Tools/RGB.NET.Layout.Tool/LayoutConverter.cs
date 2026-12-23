using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text;
using RGB.NET.Layout.Authoring;

namespace RGB.NET.Layout.Tool;

/// <summary>
/// Represents what is converted and where the layouts go.
/// </summary>
internal sealed class LayoutConvertOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets the files or directories with files to convert.
    /// </summary>
    public IReadOnlyList<string> Paths { get; init; } = [];

    /// <summary>
    /// Gets the content to convert instead of files.
    /// </summary>
    public string? Text { get; init; }

    /// <summary>
    /// Gets the directory the layouts are written to. Next to the converted files if <c>null</c>.
    /// </summary>
    public string? OutputDirectory { get; init; }

    /// <summary>
    /// Gets a value indicating whether the layouts are returned as text instead of being written.
    /// </summary>
    public bool ReturnText { get; init; }

    /// <summary>
    /// Gets a value indicating whether existing files are overwritten. Files written by the same conversion never are.
    /// </summary>
    public bool Force { get; init; }

    /// <summary>
    /// Gets a value indicating whether XML layouts of different directories are merged as well.
    /// </summary>
    public bool MergeDirectories { get; init; }

    /// <summary>
    /// Gets the prefix of the options named in messages.
    /// </summary>
    public string OptionPrefix { get; init; } = string.Empty;

    #endregion
}

/// <summary>
/// Represents a converted layout, or the problems of a file that was not converted.
/// </summary>
/// <param name="Problems">The errors and warnings.</param>
internal sealed record LayoutConvertResult(ImmutableArray<LayoutProblem> Problems)
{
    #region Properties & Fields

    /// <summary>
    /// Gets the names of the converted files.
    /// </summary>
    public string? Sources { get; init; }

    /// <summary>
    /// Gets the path of the written layout, or its file name if it is returned as text. <c>null</c> if nothing was converted.
    /// </summary>
    public string? Target { get; init; }

    /// <summary>
    /// Gets the layout if it is returned as text.
    /// </summary>
    public string? Text { get; init; }

    /// <summary>
    /// Gets what was changed by the conversion.
    /// </summary>
    public ImmutableArray<string> Notes { get; init; } = [];

    /// <summary>
    /// Gets a value indicating whether something could not be converted.
    /// </summary>
    public bool HasErrors => Problems.Any(x => x.Severity == LayoutProblemSeverity.Error);

    #endregion
}

/// <summary>
/// Converts layouts of the deprecated XML format and keyboards from keyboard-layout-editor.com (KLE) for the convert command and the tool of the MCP server.
/// </summary>
/// <remarks>
/// A file that cannot be converted does not stop the others.
/// </remarks>
internal sealed class LayoutConverter
{
    #region Constants

    /// <summary>
    /// The name of content that is not a file in the problems.
    /// </summary>
    public const string TEXT_SOURCE = "text";

    private const string XML_NAME = "Layout";
    private const string KLE_NAME = "Keyboard";

    private static readonly string[] XML_PATTERNS = ["*.xml"];
    private static readonly string[] KLE_PATTERNS = ["*.json", "*.txt"];

    #endregion

    #region Properties & Fields

    private readonly LayoutConvertOptions _options;
    private readonly List<LayoutConvertResult> _results = [];

    // The files written by this conversion with what they were converted from
    private readonly Dictionary<string, string> _written = new(OutputFile.PathComparer);

    #endregion

    #region Constructors

    private LayoutConverter(LayoutConvertOptions options)
    {
        this._options = options;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Converts layouts of the deprecated XML format.
    /// </summary>
    /// <param name="options">What is converted.</param>
    /// <returns>The converted layouts and the problems.</returns>
    public static IReadOnlyList<LayoutConvertResult> ConvertXml(LayoutConvertOptions options)
    {
        LayoutConverter converter = new(options);
        converter.ConvertXml();
        return converter._results;
    }

    /// <summary>
    /// Converts keyboards from keyboard-layout-editor.com.
    /// </summary>
    /// <param name="options">What is converted.</param>
    /// <param name="importOptions">The options of the import, the model is the file name of the layout.</param>
    /// <returns>The converted layouts and the problems.</returns>
    public static IReadOnlyList<LayoutConvertResult> ConvertKle(LayoutConvertOptions options, KleImportOptions importOptions)
    {
        LayoutConverter converter = new(options);
        converter.ConvertKle(importOptions);
        return converter._results;
    }

    private void ConvertXml()
    {
        if (_options.Text != null)
        {
            if (LoadXml(null) is { } layout)
                MergeXml([new LegacyLayoutFile(string.IsNullOrWhiteSpace(layout.Model) ? XML_NAME : layout.Model, layout)], null);
            return;
        }

        foreach (IGrouping<string, string> files in GetFiles(XML_PATTERNS).GroupBy(x => _options.MergeDirectories ? string.Empty : GetDirectory(x)))
        {
            string? target = _options.ReturnText ? null : (_options.OutputDirectory ?? files.Key);

            List<LegacyLayoutFile> layouts = [];
            HashSet<string> keptImages = [];
            foreach (string file in files)
                if (LoadXml(file) is { } layout)
                    layouts.Add(new LegacyLayoutFile(GetName(file, XML_NAME), layout) { MapImage = target == null ? null : x => MapImage(x, file, target, keptImages) });

            MergeXml(layouts, target);

            foreach (string file in keptImages)
                _results.Add(new LayoutConvertResult([
                                 new LayoutProblem(LayoutProblemSeverity.Warning,
                                                   "The images are on another drive than the output, so their paths are not changed. Copy them to the output, they have to be relative to the layout.",
                                                   file, 0, 0)
                             ]));
        }
    }

    private DeviceLayout? LoadXml(string? file)
    {
        DeviceLayout? layout = null;
        LayoutError? error = null;
        bool isXml;
        if (file != null)
            LayoutFiles.TryLoad(file, out layout, out error, out isXml);
        else
            try
            {
                layout = LayoutFiles.Load(Encoding.UTF8.GetBytes(_options.Text!), TEXT_SOURCE, out isXml);
            }
            catch (LayoutException ex)
            {
                error = ex.Error;
                isXml = false;
            }

        if (error != null)
        {
            _results.Add(new LayoutConvertResult([LayoutCommands.ToProblem(error)]));
            return null;
        }

        if (isXml) return layout;

        AddError("The layout is already in the JSON format.", file ?? TEXT_SOURCE);
        return null;
    }

    private void MergeXml(List<LegacyLayoutFile> layouts, string? directory)
    {
        foreach (ConvertedLayout converted in LegacyLayoutMerger.Merge(layouts))
        {
            string sources = _options.Text != null ? TEXT_SOURCE : string.Join(", ", converted.Sources.Select(x => x + ".xml"));
            Save(converted.Layout, converted.Layout.Source ?? sources, converted.Name, directory, new LayoutConvertResult([]) { Sources = sources, Notes = converted.Notes });
        }
    }

    // The path is relative to the directory of the XML file, it has to be relative to the directory the layout is written to
    private static string MapImage(string image, string file, string directory, HashSet<string> keptImages)
    {
        // Absolute paths and URLs do not depend on the directory
        if (Path.IsPathRooted(image) || image.Contains("://", StringComparison.Ordinal)) return image;

        string source = GetDirectory(file);
        string target = Path.GetFullPath(directory);
        if (Path.GetRelativePath(source, target) == ".") return image;

        string path = Path.GetRelativePath(target, Path.Combine(source, image));
        if (!Path.IsPathRooted(path)) return path.Replace(Path.DirectorySeparatorChar, '/');

        keptImages.Add(file);
        return image;
    }

    private void ConvertKle(KleImportOptions importOptions)
    {
        string? model = string.IsNullOrWhiteSpace(importOptions.Model) ? null : importOptions.Model;
        if (_options.Text != null)
        {
            ImportKle(_options.Text, TEXT_SOURCE, model ?? KLE_NAME, null, importOptions);
            return;
        }

        List<string> files = GetFiles(KLE_PATTERNS);
        HashSet<string> sources = new(files.Select(Path.GetFullPath), OutputFile.PathComparer);
        foreach (string file in files)
        {
            string name = model ?? GetName(file, KLE_NAME);
            string? directory = _options.ReturnText ? null : (_options.OutputDirectory ?? GetDirectory(file));

            // The downloaded JSON of KLE is a .json as well
            string path = Path.Combine(directory ?? string.Empty, LayoutFiles.GetFileName(name));
            if ((directory != null) && sources.Contains(Path.GetFullPath(path)))
            {
                AddError($"The layout would overwrite the KLE file. Use another {_options.OptionPrefix}output or {_options.OptionPrefix}model.", path);
                continue;
            }

            try
            {
                ImportKle(File.ReadAllText(file), file, name, directory, importOptions);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AddError(ex.Message, file);
            }
        }
    }

    private void ImportKle(string text, string source, string name, string? directory, KleImportOptions importOptions)
    {
        KleImportResult imported = KleImporter.Import(text, source, importOptions);
        LayoutConvertResult result = new(imported.Problems) { Sources = source };
        if (imported.Layout == null)
            _results.Add(result);
        else
            Save(imported.Layout, source, name, directory, result);
    }

    // Writes the layout, or adds it as text without a directory
    private void Save(DeviceLayout layout, string source, string name, string? directory, LayoutConvertResult result)
    {
        string text;
        try
        {
            using MemoryStream stream = new();
            DeviceLayoutSerializer.Save(layout, stream);
            text = Encoding.UTF8.GetString(stream.ToArray());
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
        {
            // Loading XML layouts is not as strict as saving, like a unit of 0
            AddFailed(ex.Message, source);
            return;
        }

        string fileName = LayoutFiles.GetFileName(name);
        if (directory == null)
        {
            _results.Add(result with { Target = fileName, Text = text });
            return;
        }

        string path = Path.Combine(directory, fileName);
        string fullPath = Path.GetFullPath(path);
        if (_written.TryGetValue(fullPath, out string? other))
        {
            AddFailed($"The layout of '{source}' is not written, '{other}' was converted to the same file. Convert them one after the other with different outputs or names.", path);
            return;
        }

        if (OutputFile.Write(path, text, _options.Force, _options.OptionPrefix) is { } problem)
        {
            _results.Add(new LayoutConvertResult([.. result.Problems, problem]));
            return;
        }

        _written[fullPath] = source;
        _results.Add(result with { Target = path });

        void AddFailed(string message, string file)
            => _results.Add(new LayoutConvertResult([.. result.Problems, new LayoutProblem(LayoutProblemSeverity.Error, message, file, 0, 0)]));
    }

    // Every file once, even if it is named twice or its directory as well
    private List<string> GetFiles(string[] patterns)
    {
        List<LayoutProblem> problems = [];
        List<string> files = LayoutCommands.GetFiles(_options.Paths, patterns, problems);
        _results.AddRange(problems.Select(x => new LayoutConvertResult([x])));

        return [.. files.DistinctBy(Path.GetFullPath, OutputFile.PathComparer)];
    }

    private void AddError(string message, string source) => _results.Add(new LayoutConvertResult([new LayoutProblem(LayoutProblemSeverity.Error, message, source, 0, 0)]));

    private static string GetDirectory(string file) => Path.GetDirectoryName(Path.GetFullPath(file)) ?? string.Empty;

    private static string GetName(string file, string fallback)
    {
        string name = Path.GetFileNameWithoutExtension(file);
        return string.IsNullOrWhiteSpace(name) ? fallback : name;
    }

    #endregion
}
