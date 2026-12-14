using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using RGB.NET.Layout.Authoring;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Views;

/// <summary>
/// Shows the text of a layout in Monaco. Typed text is checked and shown in the view, changes in the view are shown in the text.
/// </summary>
public partial class SourcePane : IAsyncDisposable
{
    #region Constants

    // Like the "$schema" of layouts, Monaco only uses it as a name
    private const string SCHEMA_URI = "https://raw.githubusercontent.com/DarthAffe/RGB.NET/master/RGB.NET.Layout/DeviceLayout.v2.schema.json";

    #endregion

    #region Properties & Fields

    [Inject]
    private EditorInterop Interop { get; set; } = null!;

    /// <summary>
    /// Gets or sets the shown layout.
    /// </summary>
    [Parameter, EditorRequired]
    public LayoutDocument Document { get; set; } = null!;

    /// <summary>
    /// Gets or sets what is called after the text was typed into.
    /// </summary>
    [Parameter]
    public EventCallback<string?> OnChanged { get; set; }

    private ElementReference _element;
    private DotNetObjectReference<SourcePane>? _self;
    private IJSObjectReference? _editor;
    private string? _error;
    private bool _isDisposed;

    // Shown once the editor is loaded
    private (int Line, int Position)? _pendingReveal;

    // What the editor shows, it is only changed if the layout changed elsewhere
    private LayoutDocument? _shownDocument;
    private string? _shownText;
    private ImmutableArray<LayoutProblem> _shownProblems;

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            _self = DotNetObjectReference.Create(this);
            try
            {
                _shownDocument = Document;
                _shownText = Document.Text;
                IJSObjectReference editor = await Interop.AttachSourceAsync(_element, _self, Document.Text, LayoutSchema.Text, SCHEMA_URI);

                // Hidden while Monaco was loading
                if (_isDisposed)
                {
                    await editor.InvokeVoidAsync("dispose");
                    await editor.DisposeAsync();
                    return;
                }

                _editor = editor;
            }
            catch (JSException ex)
            {
                _error = $"The source editor cannot be loaded: {ex.Message}";
            }

            StateHasChanged();
            return;
        }

        if (_editor == null) return;

        if ((Document != _shownDocument) || !string.Equals(Document.Text, _shownText, StringComparison.Ordinal))
        {
            bool isNewLayout = Document != _shownDocument;
            _shownDocument = Document;
            _shownText = Document.Text;
            await _editor.InvokeVoidAsync("setText", Document.Text, isNewLayout);
        }

        if (Document.Problems != _shownProblems)
        {
            _shownProblems = Document.Problems;

            // Arrays of plain values, nothing the trimmer could take away
            LayoutProblem[] problems = [.. Document.Problems.Where(x => x.Line > 0)];
            await _editor.InvokeVoidAsync("setProblems", problems.Select(x => x.Line).ToArray(), problems.Select(x => x.Position).ToArray(),
                                          problems.Select(x => x.Message).ToArray(), problems.Select(x => x.Severity == LayoutProblemSeverity.Error).ToArray());
        }

        if (_pendingReveal is (int line, int position))
        {
            _pendingReveal = null;
            await _editor.InvokeVoidAsync("reveal", line, position);
        }
    }

    /// <summary>
    /// Takes the typed text, called by the browser once typing pauses.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>A task that completes when the text is checked.</returns>
    [JSInvokable]
    public async Task SourceChanged(string text)
    {
        // The editor already shows it
        _shownText = text;
        _shownDocument?.SetText(text, true);
        await OnChanged.InvokeAsync(null);
    }

    /// <summary>
    /// Shows a position of the text.
    /// </summary>
    /// <param name="line">The line, starting at 1.</param>
    /// <param name="position">The position in the line, starting at 1.</param>
    /// <returns>A task that completes when the position is shown.</returns>
    public async Task RevealAsync(int line, int position)
    {
        if (_editor != null)
            await _editor.InvokeVoidAsync("reveal", line, position);
        else
            _pendingReveal = (line, position);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        _isDisposed = true;
        if (_editor != null)
        {
            try
            {
                await _editor.InvokeVoidAsync("dispose");
                await _editor.DisposeAsync();
            }
            catch (JSDisconnectedException)
            {
                // The page is gone, so is the editor
            }
        }

        _self?.Dispose();
        GC.SuppressFinalize(this);
    }

    #endregion
}
