using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using RGB.NET.Core;
using RGB.NET.Layout.Authoring;
using RGB.NET.Layout.WebEditor.Editing;
using RGB.NET.Layout.WebEditor.Views;

namespace RGB.NET.Layout.WebEditor;

/// <summary>
/// The editor: the toolbar, the opened layouts, the view of the shown one and its panels.
/// </summary>
public partial class App : IAsyncDisposable
{
    #region Constants

    // Layouts are small, but images of keyboards can be large
    private const long MAX_FILE_SIZE = 64L * 1024 * 1024;
    private const int MAX_FILES = 1000;

    #endregion

    #region Properties & Fields

    [Inject]
    private EditorInterop Interop { get; set; } = null!;

    private EditorSession _session = null!;
    private ImmutableArray<string> _messages = [];
    private bool _dragging;
    private Dialog _dialog;
    private SnapMode _snap;
    private bool _showSource;
    private SourcePane? _source;

    private DotNetObjectReference<App>? _self;
    private IJSObjectReference? _paste;

    private LayoutDocument? Active => _session.Active;

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void OnInitialized() => _session = new EditorSession(Interop);

    /// <inheritdoc />
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender) return;

        _self = DotNetObjectReference.Create(this);
        _paste = await Interop.AttachPasteAsync(_self);
    }

    /// <summary>
    /// Opens pasted text, called by the browser when something is pasted outside of an input.
    /// </summary>
    /// <param name="text">The pasted text.</param>
    [JSInvokable]
    public void Paste(string text)
    {
        _dialog = Dialog.None;
        _messages = _session.Paste(text);
        StateHasChanged();
    }

    private void OnDragEnter(DragEventArgs e)
    {
        // Files only, dragged text is no layout
        if (e.DataTransfer.Types.Contains("Files"))
            _dragging = true;
    }

    private async Task OpenAsync(InputFileChangeEventArgs e)
    {
        List<string> messages = [];
        IReadOnlyList<IBrowserFile> browserFiles;
        try
        {
            browserFiles = e.GetMultipleFiles(MAX_FILES);
        }
        catch (InvalidOperationException)
        {
            messages.Add($"error: At most {MAX_FILES} files can be opened at once.");
            browserFiles = [];
        }

        List<EditorFile> files = [];
        foreach (IBrowserFile file in browserFiles)
        {
            try
            {
                await using Stream stream = file.OpenReadStream(MAX_FILE_SIZE);
                using MemoryStream buffer = new();
                await stream.CopyToAsync(buffer);
                files.Add(new EditorFile(file.Name, buffer.ToArray()));
            }
            catch (IOException ex)
            {
                messages.Add($"{file.Name}: error: {ex.Message}");
            }
        }

        // The input of the drop area reads the files, it stays until they are read
        _dragging = false;

        messages.AddRange(await _session.OpenAsync(files));
        _messages = [.. messages];
    }

    private void Create(NewLayoutRequest request)
    {
        _dialog = Dialog.None;
        _messages = [];
        _session.New(request.Preset, request.Vendor, request.Model);
    }

    // Called after the layout or the selection changed, a change that could not be made says why
    private void Edited(string? error)
    {
        if (error != null)
            _messages = [$"error: {error}"];
    }

    private void Added(string? error)
    {
        _dialog = Dialog.None;
        Edited(error);
    }

    // The middle of the view on the grid
    private (string X, string Y) AddPosition(LayoutDocument document)
    {
        Size unit = document.View?.Unit ?? new Size(1, 1);
        Viewport viewport = document.Viewport;
        (double x, double y) = viewport.IsPlaced ? viewport.ToLayout(viewport.Width / 2, viewport.Height / 2) : (0, 0);
        SnapMode mode = _snap == SnapMode.Off ? SnapMode.Millimeter : _snap;

        return (LengthText.Format(Snapping.Snap(x, unit.Width, mode), unit.Width), LengthText.Format(Snapping.Snap(y, unit.Height, mode), unit.Height));
    }

    private async Task SelectProblem(LayoutProblem problem)
    {
        Active?.Select(problem);

        // The problems are in the text the source shows
        if ((_source != null) && (problem.Line > 0))
            await _source.RevealAsync(problem.Line, problem.Position);
    }

    // The answer of an AI replaces the shown layout, undo gets it back. Without one it is opened.
    private void LoadAnswer(string layout)
    {
        _dialog = Dialog.None;
        if (Active is { } document)
        {
            document.SetText(layout);
            _messages = [];
        }
        else
            _messages = _session.Paste(layout);
    }

    private async Task DownloadAsync()
    {
        if (Active is { } document)
            await Interop.DownloadAsync(document.FileName, document.Text);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_paste != null)
        {
            await _paste.InvokeVoidAsync("dispose");
            await _paste.DisposeAsync();
        }

        _self?.Dispose();
        GC.SuppressFinalize(this);
    }

    #endregion

    private enum Dialog
    {
        None,
        New,
        Paste,
        Add,
        Ai
    }
}
