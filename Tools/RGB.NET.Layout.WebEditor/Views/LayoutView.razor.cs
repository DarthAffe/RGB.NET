using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using RGB.NET.Core;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Views;

/// <summary>
/// Shows a layout, zoomed with the wheel and panned with the middle mouse button or with space held.
/// LEDs are selected by clicking them or dragging a box around them, dragged to move them and resized at the handles of a selected LED.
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
    /// Gets or sets the grid LEDs are moved and resized on.
    /// </summary>
    [Parameter]
    public SnapMode Snap { get; set; }

    /// <summary>
    /// Gets or sets what is called after the layout or the selection changed, with the reason a change could not be made or <c>null</c>.
    /// </summary>
    [Parameter]
    public EventCallback<string?> OnChanged { get; set; }

    private ElementReference _element;
    private PointerReadout? _readout;
    private DotNetObjectReference<LayoutView>? _self;
    private IJSObjectReference? _attachment;

    // The size of the view, it is known once the browser reports it
    private double _width;
    private double _height;

    private LayoutDocument? _shownDocument;
    private ImmutableArray<string> _shownSelection;
    private LayoutDrag? _drag;

    private Size Unit => Document.View?.Unit ?? new Size(1, 1);

    // What a drag changes, in units if those are exact
    private string? DragText => _drag switch
    {
        { Kind: DragKind.Move } drag => $"Δx {LengthText.Format((float)drag.OffsetX, Unit.Width)} · Δy {LengthText.Format((float)drag.OffsetY, Unit.Height)}",
        { Kind: DragKind.Resize } drag => $"w {LengthText.Format(drag.Bounds.Size.Width, Unit.Width)} · h {LengthText.Format(drag.Bounds.Size.Height, Unit.Height)}",
        _ => null
    };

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

        if (Document != _shownDocument)
            _drag = null;

        // A LED selected elsewhere, like in the problems, is moved into the view
        if ((Document != _shownDocument) || (Document.SelectedLeds != _shownSelection))
        {
            _shownDocument = Document;
            _shownSelection = Document.SelectedLeds;
            if (Document.Selection is [{ } led])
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

    /// <summary>
    /// Selects a clicked LED, called by the browser.
    /// </summary>
    /// <param name="id">The id of the LED, <c>null</c> if no LED was clicked.</param>
    /// <param name="isAdding"><c>true</c> if shift or ctrl was held, the LED is added to the selection or removed from it.</param>
    /// <returns>A task that completes when the LED is selected.</returns>
    [JSInvokable]
    public async Task Click(string? id, bool isAdding)
    {
        if (id == null)
        {
            if (!isAdding) Document.Select([]);
        }
        else if (isAdding)
            Document.ToggleSelection(id);
        else
            Document.Select([id]);

        await OnChanged.InvokeAsync(null);
    }

    /// <summary>
    /// Starts a drag, called by the browser once the pointer moved far enough.
    /// </summary>
    /// <param name="x">The horizontal position the pointer was pressed at in px.</param>
    /// <param name="y">The vertical position the pointer was pressed at in px.</param>
    /// <param name="id">The id of the LED the pointer was pressed on, <c>null</c> if none.</param>
    /// <param name="handle">The name of the handle the pointer was pressed on, <c>null</c> if none.</param>
    /// <param name="isAdding"><c>true</c> if shift or ctrl was held.</param>
    /// <returns>A task that completes when the drag started.</returns>
    [JSInvokable]
    public async Task DragStart(double x, double y, string? id, string? handle, bool isAdding)
    {
        (double layoutX, double layoutY) = Document.Viewport.ToLayout(x, y);
        ResizeHandle resizeHandle = SelectionLayer.GetHandle(handle);

        if ((resizeHandle != ResizeHandle.None) && Document.CanEdit && (Document.Selection is [{ } resized]))
            _drag = LayoutDrag.Resize(resized, resizeHandle, layoutX, layoutY, Unit, Snap);
        else if (id != null)
        {
            // A LED that is not selected is dragged on its own, unless it is added
            if (!Document.SelectedLeds.Contains(id, StringComparer.OrdinalIgnoreCase))
            {
                if (isAdding)
                    Document.AddToSelection([id]);
                else
                    Document.Select([id]);
            }

            ImmutableArray<LedLayout> selection = Document.Selection;
            if (Document.CanEdit && (selection.FirstOrDefault(led => string.Equals(led.Id, id, StringComparison.OrdinalIgnoreCase)) is { } anchor))
                _drag = LayoutDrag.Move(selection, anchor, layoutX, layoutY, Unit, Snap);
        }
        else
            _drag = LayoutDrag.Box(layoutX, layoutY, isAdding);

        await OnChanged.InvokeAsync(null);
    }

    /// <summary>
    /// Updates a drag, called by the browser.
    /// </summary>
    /// <param name="x">The horizontal position of the pointer in px.</param>
    /// <param name="y">The vertical position of the pointer in px.</param>
    /// <param name="isFree"><c>true</c> if alt is held, the grid is ignored.</param>
    [JSInvokable]
    public void DragMove(double x, double y, bool isFree)
    {
        if (_drag == null) return;

        (double layoutX, double layoutY) = Document.Viewport.ToLayout(x, y);
        _drag.Update(layoutX, layoutY, isFree);
        StateHasChanged();
    }

    /// <summary>
    /// Ends a drag and makes its change, called by the browser.
    /// </summary>
    /// <param name="x">The horizontal position of the pointer in px.</param>
    /// <param name="y">The vertical position of the pointer in px.</param>
    /// <param name="isFree"><c>true</c> if alt is held, the grid is ignored.</param>
    /// <returns>A task that completes when the change is made.</returns>
    [JSInvokable]
    public async Task DragEnd(double x, double y, bool isFree)
    {
        if (_drag is not { } drag) return;

        (double layoutX, double layoutY) = Document.Viewport.ToLayout(x, y);
        drag.Update(layoutX, layoutY, isFree);
        _drag = null;

        string? error = null;
        switch (drag.Kind)
        {
            case DragKind.Move when drag.HasChange:
                error = Document.Move(drag.OffsetX, drag.OffsetY);
                break;

            case DragKind.Resize when drag.HasChange:
                Rectangle bounds = drag.Bounds;
                error = Document.ChangeSelection(led =>
                {
                    led.X = bounds.Location.X;
                    led.Y = bounds.Location.Y;
                    led.Width = bounds.Size.Width;
                    led.Height = bounds.Size.Height;
                });
                break;

            case DragKind.Box:
                ImmutableArray<string> ids = [.. (Document.View?.Leds ?? []).Where(drag.IsInBox).Select(led => led.Id)];
                if (drag.IsAdding)
                    Document.AddToSelection(ids);
                else
                    Document.Select(ids);
                break;
        }

        await OnChanged.InvokeAsync(error);
    }

    /// <summary>
    /// Cancels a drag, called by the browser if escape is pressed while dragging.
    /// </summary>
    [JSInvokable]
    public void DragCancel()
    {
        _drag = null;
        StateHasChanged();
    }

    /// <summary>
    /// Handles a key that edits the layout, called by the browser if nothing is typed into an input.
    /// </summary>
    /// <param name="key">The key, like "ArrowLeft", "Delete" or "z".</param>
    /// <param name="isShift"><c>true</c> if shift is held.</param>
    /// <param name="isControl"><c>true</c> if ctrl or cmd is held.</param>
    /// <returns>A task that completes when the key is handled.</returns>
    [JSInvokable]
    public async Task Key(string key, bool isShift, bool isControl)
    {
        string? error = null;
        switch (isControl ? key.ToLowerInvariant() : key)
        {
            case "ArrowLeft" when !isControl:
                error = Document.Move(-Snapping.GetStep(Unit.Width, Snap, isShift), 0, true);
                break;
            case "ArrowRight" when !isControl:
                error = Document.Move(Snapping.GetStep(Unit.Width, Snap, isShift), 0, true);
                break;
            case "ArrowUp" when !isControl:
                error = Document.Move(0, -Snapping.GetStep(Unit.Height, Snap, isShift), true);
                break;
            case "ArrowDown" when !isControl:
                error = Document.Move(0, Snapping.GetStep(Unit.Height, Snap, isShift), true);
                break;
            case "Delete" or "Backspace" when !isControl:
                error = Document.Delete();
                break;
            case "Escape":
                Document.Select([]);
                break;
            case "a" when isControl:
                Document.SelectAll();
                break;
            case "z" when isControl:
                if (isShift)
                    Document.Redo();
                else
                    Document.Undo();
                break;
            case "y" when isControl:
                Document.Redo();
                break;
            default:
                return;
        }

        await OnChanged.InvokeAsync(error);
    }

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
