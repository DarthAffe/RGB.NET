using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using RGB.NET.Layout.Authoring;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Views;

/// <summary>
/// The panel below the view: the source of the layout and its problems. It can be hidden and its height is changed at its top edge.
/// </summary>
public partial class BottomPanel : IAsyncDisposable
{
    #region Properties & Fields

    [Inject]
    private EditorInterop Interop { get; set; } = null!;

    /// <summary>
    /// Gets or sets the shown layout.
    /// </summary>
    [Parameter, EditorRequired]
    public LayoutDocument Document { get; set; } = null!;

    /// <summary>
    /// Gets or sets what is called after the text was changed, with the reason a change could not be made or <c>null</c>.
    /// </summary>
    [Parameter]
    public EventCallback<string?> OnChanged { get; set; }

    /// <summary>
    /// Gets or sets what is called with a clicked problem.
    /// </summary>
    [Parameter]
    public EventCallback<LayoutProblem> OnSelect { get; set; }

    private BottomTab _tab = BottomTab.Source;
    private bool _isOpen = true;

    // Monaco is loaded once the source is shown, it stays while other tabs are shown
    private bool _isSourceLoaded = true;
    private SourcePane? _source;
    private (int Line, int Position)? _pendingReveal;

    private ElementReference _panel;
    private ElementReference _splitter;
    private IJSObjectReference? _splitterAttachment;

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
            _splitterAttachment = await Interop.AttachSplitterAsync(_splitter, _panel);

        if ((_pendingReveal is (int line, int position)) && (_source != null))
        {
            _pendingReveal = null;
            await _source.RevealAsync(line, position);
        }
    }

    /// <summary>
    /// Shows the problems.
    /// </summary>
    public void ShowProblems()
    {
        Show(BottomTab.Problems);
        StateHasChanged();
    }

    /// <summary>
    /// Shows a position of the text in the source.
    /// </summary>
    /// <param name="line">The line, starting at 1.</param>
    /// <param name="position">The position in the line, starting at 1.</param>
    /// <returns>A task that completes when the source is shown.</returns>
    public Task RevealAsync(int line, int position)
    {
        if (line <= 0) return Task.CompletedTask;

        // The source is there after the next render
        Show(BottomTab.Source);
        _pendingReveal = (line, position);
        StateHasChanged();
        return Task.CompletedTask;
    }

    private bool IsShown(BottomTab tab) => _isOpen && (_tab == tab);

    private void Show(BottomTab tab)
    {
        _tab = tab;
        _isOpen = true;
        if (tab == BottomTab.Source)
            _isSourceLoaded = true;
    }

    private void Toggle() => _isOpen = !_isOpen;

    // Problems without a LED are only found in the text
    private async Task SelectAsync(LayoutProblem problem)
    {
        await OnSelect.InvokeAsync(problem);
        if ((problem.Led == null) && (problem.Line > 0))
            await RevealAsync(problem.Line, problem.Position);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_splitterAttachment != null)
        {
            try
            {
                await _splitterAttachment.InvokeVoidAsync("dispose");
                await _splitterAttachment.DisposeAsync();
            }
            catch (JSDisconnectedException)
            {
                // The page is gone, so is the splitter
            }
        }

        GC.SuppressFinalize(this);
    }

    #endregion

    private enum BottomTab
    {
        Source,
        Problems
    }
}
