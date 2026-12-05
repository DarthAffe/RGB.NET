using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using RGB.NET.Core;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Views;

/// <summary>
/// Shows a layout, zoomed with the wheel and panned with the middle mouse button or with space held.
/// </summary>
public partial class LayoutView : IAsyncDisposable
{
    #region Constants

    private const double ZOOM_STEP = 1.25;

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
    /// Gets or sets what is drawn of the layout.
    /// </summary>
    [Parameter, EditorRequired]
    public LayoutScene Scene { get; set; } = null!;

    /// <summary>
    /// Gets or sets what is called with the id of a clicked LED, or <c>null</c> if no LED was clicked.
    /// </summary>
    [Parameter]
    public EventCallback<string?> OnSelect { get; set; }

    private ElementReference _element;
    private PointerReadout? _readout;
    private DotNetObjectReference<LayoutView>? _self;
    private IJSObjectReference? _attachment;

    // The size of the view, it is known once the browser reports it
    private double _width;
    private double _height;

    private LayoutDocument? _shownDocument;
    private string? _shownLed;

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void OnParametersSet()
    {
        // Every layout has a viewport of its own
        Viewport viewport = Document.Viewport;
        if ((_width > 0) && ((viewport.Width != _width) || (viewport.Height != _height)))
            viewport.Resize(_width, _height);

        if (!viewport.IsPlaced && (_width > 0))
            viewport.Fit(Scene.Bounds);

        // A LED selected elsewhere, like in the problems, is moved into the view
        if ((Document != _shownDocument) || !string.Equals(Document.SelectedLed, _shownLed, StringComparison.OrdinalIgnoreCase))
        {
            _shownDocument = Document;
            _shownLed = Document.SelectedLed;
            if (Document.Selection is { } led)
                viewport.Show(new Rectangle(led.X, led.Y, Math.Max(led.Width, 1), Math.Max(led.Height, 1)));
        }
    }

    /// <inheritdoc />
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender) return;

        _self = DotNetObjectReference.Create(this);
        _attachment = await Interop.AttachViewAsync(_element, _self);
    }

    /// <summary>
    /// Sets the size of the view, called by the browser.
    /// </summary>
    /// <param name="width">The width in px.</param>
    /// <param name="height">The height in px.</param>
    [JSInvokable]
    public void Resize(double width, double height)
    {
        _width = width;
        _height = height;

        Document.Viewport.Resize(width, height);
        if (!Document.Viewport.IsPlaced)
            Document.Viewport.Fit(Scene.Bounds);

        StateHasChanged();
    }

    /// <summary>
    /// Zooms at a position, called by the browser.
    /// </summary>
    /// <param name="x">The horizontal position in the view in px.</param>
    /// <param name="y">The vertical position in the view in px.</param>
    /// <param name="factor">The factor to zoom by.</param>
    [JSInvokable]
    public void Zoom(double x, double y, double factor)
    {
        Document.Viewport.ZoomAt(factor, x, y);
        StateHasChanged();
    }

    /// <summary>
    /// Pans the view, called by the browser.
    /// </summary>
    /// <param name="x">The horizontal distance in px.</param>
    /// <param name="y">The vertical distance in px.</param>
    [JSInvokable]
    public void Pan(double x, double y)
    {
        Document.Viewport.Pan(x, y);
        StateHasChanged();
    }

    /// <summary>
    /// Shows the position of the pointer, called by the browser.
    /// </summary>
    /// <param name="x">The horizontal position in the view in px.</param>
    /// <param name="y">The vertical position in the view in px.</param>
    [JSInvokable]
    public void Point(double x, double y)
    {
        (double layoutX, double layoutY) = Document.Viewport.ToLayout(x, y);
        _readout?.Show(layoutX, layoutY);
    }

    /// <summary>
    /// Hides the position of the pointer, called by the browser.
    /// </summary>
    [JSInvokable]
    public void Leave() => _readout?.Hide();

    private void ZoomBy(double factor) => Document.Viewport.ZoomBy(factor);

    private void Fit() => Document.Viewport.Fit(Scene.Bounds);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_attachment != null)
        {
            await _attachment.InvokeVoidAsync("dispose");
            await _attachment.DisposeAsync();
        }

        _self?.Dispose();
        GC.SuppressFinalize(this);
    }

    #endregion
}
