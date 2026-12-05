using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using RGB.NET.Layout.Authoring;

namespace RGB.NET.Layout.WebEditor.Editing;

/// <summary>
/// Represents everything opened in the editor: the layouts and the images they use.
/// </summary>
/// <param name="urls">Creates the URLs the images are shown from.</param>
public sealed class EditorSession(IObjectUrls urls)
{
    #region Constants

    private const string PASTED = "Pasted";

    #endregion

    #region Properties & Fields

    private readonly List<LayoutDocument> _documents = [];

    /// <summary>
    /// Gets the opened images.
    /// </summary>
    public ImageLibrary Images { get; } = new();

    /// <summary>
    /// Gets the opened layouts in the order they were opened.
    /// </summary>
    public IReadOnlyList<LayoutDocument> Documents => _documents;

    /// <summary>
    /// Gets the layout that is shown, <c>null</c> if none is opened.
    /// </summary>
    public LayoutDocument? Active { get; private set; }

    #endregion

    #region Methods

    /// <summary>
    /// Opens files: layouts in the JSON or the deprecated XML format, KLE keyboards and images.
    /// </summary>
    /// <remarks>
    /// XML layouts of the same device for different physical layouts, like "K95-ANSI.xml" and "K95-ISO.xml", are merged into one layout with variants.
    /// The first opened layout is shown.
    /// </remarks>
    /// <param name="files">The files to open.</param>
    /// <returns>The reasons files could not be opened.</returns>
    public async Task<ImmutableArray<string>> OpenAsync(IEnumerable<EditorFile> files)
    {
        ArgumentNullException.ThrowIfNull(files);

        List<string> messages = [];
        List<(EditorFile File, EditorFileKind Kind)> classified = [.. files.Select(x => (x, x.GetKind()))];

        // Images first, the layouts opened with them are checked with them
        bool hasNewImages = false;
        foreach ((EditorFile file, _) in classified.Where(x => x.Kind == EditorFileKind.Image))
        {
            string url = await urls.CreateAsync(file.Content, file.GetImageType()!);
            if (Images.Add(file.Name, url) is { } replaced)
                await urls.RevokeAsync(replaced);

            hasNewImages = true;
        }

        if (hasNewImages)
            foreach (LayoutDocument document in _documents)
                document.Check();

        List<LayoutDocument> opened = [];
        List<EditorFile> xml = [];
        foreach ((EditorFile file, EditorFileKind kind) in classified)
            switch (kind)
            {
                case EditorFileKind.Json:
                    opened.Add(new LayoutDocument(GetName(file.Name), LayoutOrigin.Json, file.GetText(), Path.ChangeExtension(Path.GetFileName(file.Name), ".json"), null, [], Images));
                    break;

                case EditorFileKind.Kle:
                    OpenKle(GetName(file.Name), file.Name, file.GetText(), opened, messages);
                    break;

                // Converted together, so they can be merged
                case EditorFileKind.Xml:
                    xml.Add(file);
                    break;

                case EditorFileKind.Unknown:
                    messages.Add($"{file.Name}: error: The file is no layout, KLE keyboard or image.");
                    break;
            }

        OpenXml(xml, opened, messages);
        Add(opened);

        return [.. messages];
    }

    /// <summary>
    /// Opens a pasted layout in the JSON or the deprecated XML format or a KLE keyboard.
    /// </summary>
    /// <param name="text">The pasted text.</param>
    /// <returns>The reasons the text could not be opened.</returns>
    public ImmutableArray<string> Paste(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        List<string> messages = [];
        List<LayoutDocument> opened = [];
        EditorFile file = new(PASTED, Encoding.UTF8.GetBytes(text));
        switch (file.GetKind())
        {
            case EditorFileKind.Json:
                opened.Add(new LayoutDocument(PASTED, LayoutOrigin.Json, text, null, null, [], Images));
                break;

            case EditorFileKind.Kle:
                OpenKle(PASTED, PASTED, text, opened, messages);
                break;

            case EditorFileKind.Xml:
                OpenXml([file], opened, messages);
                break;

            default:
                messages.Add("The pasted text is no layout or KLE keyboard.");
                break;
        }

        Add(opened);
        return [.. messages];
    }

    /// <summary>
    /// Creates a layout from a preset.
    /// </summary>
    /// <param name="preset">The preset.</param>
    /// <param name="vendor">The vendor of the device, the one of the preset if <c>null</c> or empty.</param>
    /// <param name="model">The model of the device, the one of the preset if <c>null</c> or empty.</param>
    /// <returns>The created layout, it is shown.</returns>
    public LayoutDocument New(LayoutPreset preset, string? vendor = null, string? model = null)
    {
        ArgumentNullException.ThrowIfNull(preset);

        vendor = string.IsNullOrWhiteSpace(vendor) ? null : vendor.Trim();
        model = string.IsNullOrWhiteSpace(model) ? null : model.Trim();

        LayoutDocument document = new(model ?? preset.Name, LayoutOrigin.Preset, preset.Create(vendor, model), null, $"Created from the preset '{preset.Name}'.", [], Images);
        Add([document]);
        return document;
    }

    /// <summary>
    /// Shows a layout.
    /// </summary>
    /// <param name="document">The layout, it has to be opened.</param>
    /// <exception cref="ArgumentException">The layout is not opened.</exception>
    public void Activate(LayoutDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!_documents.Contains(document)) throw new ArgumentException("The layout is not opened.", nameof(document));

        Active = document;
    }

    /// <summary>
    /// Closes a layout. The next one is shown if it was shown.
    /// </summary>
    /// <param name="document">The layout.</param>
    public void Close(LayoutDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        int index = _documents.IndexOf(document);
        if (index < 0) return;

        _documents.RemoveAt(index);
        if (Active == document)
            Active = _documents.Count == 0 ? null : _documents[Math.Min(index, _documents.Count - 1)];
    }

    private void Add(List<LayoutDocument> documents)
    {
        if (documents.Count == 0) return;

        _documents.AddRange(documents);
        Active = documents[0];
    }

    private void OpenKle(string name, string source, string text, List<LayoutDocument> opened, List<string> messages)
    {
        KleImportResult result = KleImporter.Import(text, source);
        if (result.Layout == null)
        {
            messages.AddRange(result.Problems.Select(x => x.ToString()));
            return;
        }

        if (TryWrite(result.Layout, source, messages) is { } json)
            opened.Add(new LayoutDocument(name, LayoutOrigin.Kle, json, null, $"Imported from the KLE keyboard '{source}'.", result.Problems, Images));
    }

    private void OpenXml(List<EditorFile> files, List<LayoutDocument> opened, List<string> messages)
    {
        List<LegacyLayoutFile> layouts = [];
        foreach (EditorFile file in files)
        {
            try
            {
                layouts.Add(new LegacyLayoutFile(GetName(file.Name), LayoutFiles.Load(file.Content, file.Name, out _)));
            }
            catch (LayoutException ex)
            {
                messages.Add(new LayoutProblem(LayoutProblemSeverity.Error, ex.Error.Message, ex.Error.Source, ex.Error.Line, ex.Error.Position).ToString());
            }
        }

        foreach (ConvertedLayout converted in LegacyLayoutConverter.Convert(layouts))
        {
            string sources = string.Join(", ", converted.Sources.Select(x => $"'{x}'"));
            if (TryWrite(converted.Layout, converted.Name, messages) is not { } json) continue;

            ImmutableArray<LayoutProblem> notes = [.. converted.Notes.Select(x => new LayoutProblem(LayoutProblemSeverity.Warning, x, converted.Name, 0, 0) { Kind = LayoutProblemKind.Import })];
            opened.Add(new LayoutDocument(converted.Name, LayoutOrigin.Xml, json, converted.Name + ".json", $"Converted from the XML {(converted.Sources.Length == 1 ? "layout" : "layouts")} {sources}.",
                                          notes, Images));
        }
    }

    private static string? TryWrite(DeviceLayout layout, string source, List<string> messages)
    {
        try
        {
            using MemoryStream stream = new();
            DeviceLayoutSerializer.Save(layout, stream);
            return Encoding.UTF8.GetString(stream.ToArray());
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
        {
            messages.Add($"{source}: error: {ex.Message}");
            return null;
        }
    }

    // "Layouts/K95.xml" is "K95"
    private static string GetName(string path) => Path.GetFileNameWithoutExtension(path.Replace('\\', '/').Split('/')[^1]);

    #endregion
}
