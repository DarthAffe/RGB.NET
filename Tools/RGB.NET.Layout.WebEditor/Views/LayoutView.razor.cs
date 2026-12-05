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
/// Shows a layout, zoomed with the wheel and panned with the middle mouse button, with space held or with the pan tool.
/// With the select tool LEDs are selected by clicking them or dragging a box around them, dragged to move them and resized at the handles of a selected LED.
/// The measure tool measures what is dragged over, the tools that add LEDs place them where the view is clicked.
/// </summary>
public partial class LayoutView : IAsyncDisposable
{
    #region Constants

    private const double ZOOM_STEP = 1.25;

    private static readonly (SnapMode Mode, string Label)[] SNAP_MODES = [(SnapMode.QuarterUnit, "0.25u"), (SnapMode.Millimeter, "1 mm"), (SnapMode.Off, "Off")];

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
    /// Gets or sets what is called with a chosen grid.
    /// </summary>
    [Parameter]
    public EventCallback<SnapMode> SnapChanged { get; set; }

    /// <summary>
    /// Gets or sets what the pointer does.
    /// </summary>
    [Parameter]
    public EditorTool Tool { get; set; }

    /// <summary>
    /// Gets or sets what is called with a tool chosen by a key, like V for the select tool.
    /// </summary>
    [Parameter]
    public EventCallback<EditorTool> OnTool { get; set; }

    /// <summary>
    /// Gets or sets the LEDs that would be added, drawn as a preview.
    /// </summary>
    [Parameter]
    public ImmutableArray<LedLayout> Preview { get; set; } = [];

    /// <summary>
    /// Gets or sets what is called with the position in mm a tool that adds LEDs places them at.
    /// </summary>
    [Parameter]
    public EventCallback<(double X, double Y)> OnPlace { get; set; }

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
    private EditorTool _shownTool;

    // The last measured distance, it stays until the next click
    private LayoutDrag? _measurement;

    private Size Unit => Document.View?.Unit ?? new Size(1, 1);

    // What a drag changes, in units if those are exact
    private string? DragText => (_drag ?? _measurement) switch
    {
        { Kind: DragKind.Move } drag => $"Δx {LengthText.Format((float)drag.OffsetX, Unit.Width)} · Δy {LengthText.Format((float)drag.OffsetY, Unit.Height)}",
        { Kind: DragKind.Resize } drag => $"w {LengthText.Format(drag.Bounds.Size.Width, Unit.Width)} · h {LengthText.Format(drag.Bounds.Size.Height, Unit.Height)}",
        { Kind: DragKind.Measure } drag => $"Δx {DisplayFormat.Number(Math.Abs(drag.EndX - drag.StartX))} · Δy {DisplayFormat.Number(Math.Abs(drag.EndY - drag.StartY))} · {DisplayFormat.Number(drag.Distance)} mm",
        _ => null
    };

    // The id and the size of the selection above it, in px of the view
    private (string Text, string Style)? SelectionTag
    {
        get
        {
            if ((_drag != null) || (Tool != EditorTool.Select) || Document.Selection is not { IsEmpty: false } selection) return null;

            float left = selection.Min(led => led.X);
            float top = selection.Min(led => led.Y);
            double width = selection.Max(led => (double)led.X + led.Width) - left;
            double height = selection.Max(led => (double)led.Y + led.Height) - top;

            Viewport viewport = Document.Viewport;
            (double x, double y) = viewport.ToView(left, top);
            if ((x > viewport.Width) || (y > viewport.Height) || ((x + (width * viewport.Scale)) < 0) || ((y + (height * viewport.Scale)) < 0)) return null;

            string name = selection.Length == 1 ? selection[0].Id : $"{selection.Length} LEDs";
            return ($"{name} · {Length(width, Unit.Width)} × {Length(height, Unit.Height)}",
                    FormattableString.Invariant($"left: {Math.Max(x, 4):0.#}px; top: {Math.Max(y - 28, 4):0.#}px"));
        }
    }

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

        if ((Document != _shownDocument) || (Tool != _shownTool))
        {
            _drag = null;
            _measurement = null;
            _shownTool = Tool;
        }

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
    /// Selects a clicked LED or places new LEDs, called by the browser.
    /// </summary>
    /// <param name="x">The horizontal position in the view in px.</param>
    /// <param name="y">The vertical position in the view in px.</param>
    /// <param name="id">The id of the LED, <c>null</c> if no LED was clicked.</param>
    /// <param name="isAdding"><c>true</c> if shift or ctrl was held, the LED is added to the selection or removed from it.</param>
    /// <returns>A task that completes when the LED is selected.</returns>
    [JSInvokable]
    public async Task Click(double x, double y, string? id, bool isAdding)
    {
        if (Tool.GetNewLedsKind() != null)
        {
            await OnPlace.InvokeAsync(Document.Viewport.ToLayout(x, y));
            return;
        }

        if (Tool != EditorTool.Select)
        {
            _measurement = null;
            StateHasChanged();
            return;
        }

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
        if (Tool == EditorTool.Measure)
        {
            _drag = LayoutDrag.Measure(layoutX, layoutY);
            _measurement = null;
            StateHasChanged();
            return;
        }

        // Adding LEDs only takes clicks
        if (Tool != EditorTool.Select) return;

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
            case DragKind.Measure:
                _measurement = drag;
                StateHasChanged();
                return;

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
    /// <param name="key">The key, like "ArrowLeft", "Delete", "z" or "v" for the select tool.</param>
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
            case "Escape" when _measurement != null:
                _measurement = null;
                StateHasChanged();
                return;
            case "Escape" when Tool != EditorTool.Select:
                await OnTool.InvokeAsync(EditorTool.Select);
                return;
            case "Escape":
                Document.Select([]);
                break;
            case "v" when !isControl:
                await OnTool.InvokeAsync(EditorTool.Select);
                return;
            case "h" when !isControl:
                await OnTool.InvokeAsync(EditorTool.Pan);
                return;
            case "m" when !isControl:
                await OnTool.InvokeAsync(EditorTool.Measure);
                return;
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

    // In units if those are exact, without the rounding of adding floats
    private static string Length(double value, float unit)
    {
        float length = Snapping.Clean(value, unit);
        string text = LengthText.Format(length, unit);
        return text.EndsWith('u') ? text : $"{DisplayFormat.Number(length)} mm";
    }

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
