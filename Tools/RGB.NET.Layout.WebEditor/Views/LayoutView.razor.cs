using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using RGB.NET.Core;
using RGB.NET.Layout.Authoring.Shapes;
using RGB.NET.Layout.WebEditor.Editing;

namespace RGB.NET.Layout.WebEditor.Views;

/// <summary>
/// Shows a layout, zoomed with the wheel and panned with the middle mouse button, with space held or with the pan tool.
/// With the select tool LEDs are selected by clicking them or dragging a box around them, dragged to move them and resized at the handles of a selected LED.
/// The measure tool measures what is dragged over, the tools that add LEDs place them where the view is clicked.
/// While the shape of a LED is edited its points and handles are dragged, a double-click on a line adds a point.
/// The pen draws a shape: a click adds a corner, a drag a smooth point and a click on the first point closes it.
/// A shape is sliced by cuts dragged across it.
/// </summary>
public partial class LayoutView : IAsyncDisposable
{
    #region Constants

    private const double ZOOM_STEP = 1.25;

    // How close to the first point of a drawn shape a click closes it, in px
    private const double CLOSE_DISTANCE = 8;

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
    /// Gets or sets what is called to turn the grid off or back on, like with G.
    /// </summary>
    [Parameter]
    public EventCallback OnToggleSnap { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the grid is the one of the shape tools, the points of shapes are placed on it.
    /// </summary>
    [Parameter]
    public bool IsShapeSnap { get; set; }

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

    /// <summary>
    /// Gets or sets the shape drawn with the pen.
    /// </summary>
    [Parameter]
    public PenDrawing? Pen { get; set; }

    /// <summary>
    /// Gets or sets what is called after the shape drawn with the pen was closed, to add it.
    /// </summary>
    [Parameter]
    public EventCallback OnPenClosed { get; set; }

    /// <summary>
    /// Gets or sets the shape that is sliced.
    /// </summary>
    [Parameter]
    public SliceSession? Slice { get; set; }

    /// <summary>
    /// Gets or sets what is called to replace the sliced LED by its pieces, like with Enter.
    /// </summary>
    [Parameter]
    public EventCallback OnSliceApply { get; set; }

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

    // The shape of the selected LED while it is edited
    private PathEditor? _pathEditor;

    // A point of the pen is pressed and its handle dragged
    private bool _isPenDragging;

    // The notice about the rewritten text is closed until the next change loses something
    private LayoutDocument? _closedRewriteDocument;
    private int _closedRewriteCount;

    private bool IsRewriteShown => Document.IsRewritten && ((_closedRewriteDocument != Document) || (_closedRewriteCount != Document.RewriteCount));

    private PenDrawing? ActivePen => Tool == EditorTool.Pen ? Pen : null;

    private SliceSession? ActiveSlice => Tool == EditorTool.Slice ? Slice : null;

    private Size Unit => Document.View?.Unit ?? new Size(1, 1);

    // What a drag changes, in units if those are exact
    private string? DragText => _pathEditor is { Dragged: { } dragged } editor ? PathDragText(editor, dragged)
                              : ActiveSlice is { IsDragging: true, SelectedCut: { } cut } slice ? $"cut {cut + 1} · {DisplayFormat.Number(Math.Round(slice.Cuts[cut].A.DistanceTo(slice.Cuts[cut].B), 2))} mm"
                              : (_drag ?? _measurement) switch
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

        SyncPathEditor();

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

        // The line to where the next point of the pen goes
        if ((ActivePen is { Nodes.Count: > 0, IsClosed: false } pen) && !_isPenDragging)
        {
            pen.Cursor = SnapPoint(layoutX, layoutY, false);
            StateHasChanged();
        }
    }

    /// <summary>
    /// Hides the position of the pointer, called by the browser.
    /// </summary>
    [JSInvokable]
    public void Leave()
    {
        _readout?.Hide();
        if (ActivePen is not { Cursor: not null } pen) return;

        pen.Cursor = null;
        StateHasChanged();
    }

    /// <summary>
    /// Selects a clicked LED or places new LEDs, called by the browser.
    /// </summary>
    /// <param name="x">The horizontal position in the view in px.</param>
    /// <param name="y">The vertical position in the view in px.</param>
    /// <param name="id">The id of the LED, <c>null</c> if no LED was clicked.</param>
    /// <param name="handle">The name of the handle that was clicked, <c>null</c> if none.</param>
    /// <param name="isAdding"><c>true</c> if shift or ctrl was held, the LED is added to the selection or removed from it.</param>
    /// <param name="isFree"><c>true</c> if alt was held, the grid is ignored.</param>
    /// <returns>A task that completes when the LED is selected.</returns>
    [JSInvokable]
    public async Task Click(double x, double y, string? id, string? handle, bool isAdding, bool isFree)
    {
        if (ActivePen is { } pen)
        {
            await PenPressAsync(pen, x, y, isFree);
            return;
        }

        // A cut is selected, while numbering a piece gets the next number
        if (ActiveSlice is { } slice)
        {
            switch (SliceTarget.Parse(handle))
            {
                case { IsPiece: true } piece:
                    slice.ClickPiece(piece.Index);
                    break;
                case { } cut:
                    slice.SelectedCut = cut.Index;
                    break;
                default:
                    slice.SelectedCut = null;
                    break;
            }

            // The panel shows the numbers
            await OnChanged.InvokeAsync(null);
            return;
        }

        if (_pathEditor is { } editor)
        {
            // A point is selected, a click next to the shape ends editing it
            switch (PathTarget.Parse(handle))
            {
                case { Part: PathPart.Node } node:
                    editor.Select(node);
                    StateHasChanged();
                    return;
                case not null:
                    return;
            }

            // The outline of the device is edited until a LED is clicked
            if (string.Equals(id, editor.LedId, StringComparison.OrdinalIgnoreCase) || (editor.IsDevice && (id == null)))
            {
                editor.Select(null);
                StateHasChanged();
                return;
            }

            await OnTool.InvokeAsync(EditorTool.Select);
        }
        else if (Tool.GetNewLedsKind() != null)
        {
            await OnPlace.InvokeAsync(Document.Viewport.ToLayout(x, y));
            return;
        }
        else if (Tool is not (EditorTool.Select or EditorTool.EditShape or EditorTool.EditOutline))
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
    /// Edits the shape of a double-clicked LED, or adds a point to the edited shape where a line of it is double-clicked. Called by the browser.
    /// </summary>
    /// <param name="x">The horizontal position in the view in px.</param>
    /// <param name="y">The vertical position in the view in px.</param>
    /// <param name="id">The id of the LED, <c>null</c> if no LED was double-clicked.</param>
    /// <param name="handle">The name of the handle that was double-clicked, <c>null</c> if none.</param>
    /// <returns>A task that completes when the shape is edited.</returns>
    [JSInvokable]
    public async Task DoubleClick(double x, double y, string? id, string? handle)
    {
        if (!Document.CanEdit) return;

        if ((_pathEditor is { } editor) && (PathTarget.Parse(handle) is { Part: PathPart.Segment } segment))
        {
            (double layoutX, double layoutY) = Document.Viewport.ToLayout(x, y);
            if (editor.Insert(segment, layoutX, layoutY) is { } outline)
                await OnChanged.InvokeAsync(editor.Apply(Document, outline));

            return;
        }

        if ((id == null) || (Tool is not (EditorTool.Select or EditorTool.EditShape or EditorTool.EditOutline))) return;

        Document.Select([id]);
        await OnTool.InvokeAsync(EditorTool.EditShape);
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
    /// <param name="isFree"><c>true</c> if alt was held, the grid is ignored.</param>
    /// <returns>A task that completes when the drag started.</returns>
    [JSInvokable]
    public async Task DragStart(double x, double y, string? id, string? handle, bool isAdding, bool isFree)
    {
        // A point of the pen with its handle where the drag goes
        if (ActivePen is { } pen)
        {
            _isPenDragging = await PenPressAsync(pen, x, y, isFree);
            return;
        }

        (double layoutX, double layoutY) = Document.Viewport.ToLayout(x, y);

        // An end of a cut, or a new cut
        if (ActiveSlice is { } slice)
        {
            slice.StartDrag(SliceTarget.Parse(handle), layoutX, layoutY, Unit, Snap, isFree);
            StateHasChanged();
            return;
        }
        if (Tool == EditorTool.Measure)
        {
            _drag = LayoutDrag.Measure(layoutX, layoutY);
            _measurement = null;
            StateHasChanged();
            return;
        }

        // The LED of an edited shape is moved as a whole
        if (_pathEditor is { } editor)
        {
            if (PathTarget.Parse(handle) is { } target)
            {
                if (editor.StartDrag(target, layoutX, layoutY, Unit, Snap)) StateHasChanged();
                return;
            }

            if (editor.IsDevice || !string.Equals(id, editor.LedId, StringComparison.OrdinalIgnoreCase) || Document.Selection is not [{ } edited]) return;

            _drag = LayoutDrag.Move([edited], edited, layoutX, layoutY, Unit, Snap);
            await OnChanged.InvokeAsync(null);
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
        (double layoutX, double layoutY) = Document.Viewport.ToLayout(x, y);
        if (_isPenDragging && (ActivePen is { } pen))
        {
            pen.SetHandle(new ShapePoint(layoutX, layoutY));
            StateHasChanged();
            return;
        }

        if (ActiveSlice is { IsDragging: true } slice)
        {
            slice.UpdateDrag(layoutX, layoutY, isFree);
            StateHasChanged();
            return;
        }

        if (_pathEditor is { Dragged: not null } editor)
        {
            editor.UpdateDrag(layoutX, layoutY, isFree);
            StateHasChanged();
            return;
        }

        if (_drag == null) return;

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
        (double layoutX, double layoutY) = Document.Viewport.ToLayout(x, y);
        if (_isPenDragging)
        {
            _isPenDragging = false;
            ActivePen?.SetHandle(new ShapePoint(layoutX, layoutY));
            StateHasChanged();
            return;
        }

        // The panel shows the pieces
        if (ActiveSlice is { IsDragging: true } slice)
        {
            slice.EndDrag(layoutX, layoutY, isFree);
            await OnChanged.InvokeAsync(null);
            return;
        }

        if (_pathEditor is { Dragged: not null } editor)
        {
            if (editor.EndDrag(layoutX, layoutY, isFree) is { } outline)
                await OnChanged.InvokeAsync(editor.Apply(Document, outline));
            else
                StateHasChanged();

            return;
        }

        if (_drag is not { } drag) return;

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
        // The point stays, as a corner
        if (_isPenDragging && (ActivePen is { Nodes.Count: > 0 } pen))
            pen.SetHandle(pen.Nodes[^1].Point);

        _isPenDragging = false;
        _pathEditor?.CancelDrag();
        ActiveSlice?.CancelDrag();
        _drag = null;
        StateHasChanged();
    }

    /// <summary>
    /// Handles a key that edits the layout, called by the browser if nothing is typed into an input.
    /// </summary>
    /// <param name="key">The key, like "ArrowLeft", "Delete", "z" or "v" for the select tool. "c" and "Enter" only come while a shape is edited.</param>
    /// <param name="isShift"><c>true</c> if shift is held.</param>
    /// <param name="isControl"><c>true</c> if ctrl or cmd is held.</param>
    /// <returns>A task that completes when the key is handled.</returns>
    [JSInvokable]
    public async Task Key(string key, bool isShift, bool isControl)
    {
        if ((_pathEditor != null) && !isControl && (await PathKeyAsync(key, isShift))) return;
        if ((ActivePen is { } pen) && !isControl && (await PenKeyAsync(pen, key))) return;
        if ((ActiveSlice is { } slice) && !isControl && (await SliceKeyAsync(slice, key))) return;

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
            case "p" when !isControl:
                await OnTool.InvokeAsync(EditorTool.Pen);
                return;
            case "g" when !isControl:
                await OnToggleSnap.InvokeAsync();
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

    // The keys of an edited shape, the others are the ones of the select tool
    private async Task<bool> PathKeyAsync(string key, bool isShift)
    {
        PathEditor editor = _pathEditor!;
        ShapeOutline? outline;
        string? error = null;
        switch (key)
        {
            case "Escape" or "Enter":
                await OnTool.InvokeAsync(EditorTool.Select);
                return true;
            case "Delete" or "Backspace":
                outline = editor.DeleteSelected(out error);
                break;
            case "c":
                outline = editor.ToggleSelected();
                break;
            case "ArrowLeft" or "ArrowRight" or "ArrowUp" or "ArrowDown" when editor.Selected != null:
                float stepX = Snapping.GetStep(Unit.Width, Snap, isShift);
                float stepY = Snapping.GetStep(Unit.Height, Snap, isShift);
                outline = key switch
                {
                    "ArrowLeft" => editor.MoveSelected(-stepX, 0),
                    "ArrowRight" => editor.MoveSelected(stepX, 0),
                    "ArrowUp" => editor.MoveSelected(0, -stepY),
                    _ => editor.MoveSelected(0, stepY)
                };
                break;
            default:
                return false;
        }

        // Without a selected point Delete does not delete the LED
        if (outline != null)
            error = editor.Apply(Document, outline);

        await OnChanged.InvokeAsync(error);
        return true;
    }

    // A press of the pen closes the shape on its first point or adds a point, true if a point was added
    private async Task<bool> PenPressAsync(PenDrawing pen, double x, double y, bool isFree)
    {
        if (!Document.CanEdit || pen.IsClosed) return false;

        (double layoutX, double layoutY) = Document.Viewport.ToLayout(x, y);
        if (pen.IsOnStart(layoutX, layoutY, CLOSE_DISTANCE / Document.Viewport.Scale))
        {
            pen.Close();
            await OnPenClosed.InvokeAsync();
            return false;
        }

        // The panel counts the points
        pen.Add(SnapPoint(layoutX, layoutY, isFree));
        await OnChanged.InvokeAsync(null);
        return true;
    }

    // Backspace takes the last point back, Enter closes the shape and Esc starts over or ends drawing
    private async Task<bool> PenKeyAsync(PenDrawing pen, string key)
    {
        switch (key)
        {
            case "Backspace" or "Delete":
                pen.RemoveLast();
                break;
            case "Enter":
                if (pen.IsClosed || pen.Close())
                    await OnPenClosed.InvokeAsync();
                break;
            case "Escape" when pen.Nodes.Count > 0:
                pen.Clear();
                break;
            default:
                return false;
        }

        await OnChanged.InvokeAsync(null);
        return true;
    }

    // Delete removes the selected cut, Enter slices
    private async Task<bool> SliceKeyAsync(SliceSession slice, string key)
    {
        switch (key)
        {
            case "Delete" or "Backspace":
                slice.RemoveSelectedCut();
                await OnChanged.InvokeAsync(null);
                return true;
            case "Enter":
                await OnSliceApply.InvokeAsync();
                return true;
            case "ArrowLeft" or "ArrowRight" or "ArrowUp" or "ArrowDown":
                return true;
            default:
                return false;
        }
    }

    private ShapePoint SnapPoint(double x, double y, bool isFree)
    {
        SnapMode mode = isFree ? SnapMode.Off : Snap;
        return new ShapePoint(Snapping.Snap(x, Unit.Width, mode), Snapping.Snap(y, Unit.Height, mode));
    }

    // The shape follows the selected LED, undo and changes elsewhere come back here
    private void SyncPathEditor()
    {
        if ((Tool == EditorTool.EditOutline) && Document.CanEdit && (Document.View is { } view))
        {
            if (_pathEditor is { IsDevice: true } device)
                device.Sync(view);
            else
                _pathEditor = PathEditor.Create(view);

            return;
        }

        LedLayout? led = (Tool == EditorTool.EditShape) && Document.CanEdit && (Document.Selection is [{ } selected]) ? selected : null;
        if (led == null)
            _pathEditor = null;
        else if ((_pathEditor == null) || !string.Equals(_pathEditor.LedId, led.Id, StringComparison.OrdinalIgnoreCase))
            _pathEditor = PathEditor.Create(led);
        else
            _pathEditor.Sync(led);
    }

    // Where the dragged point is, or how long and in which direction the dragged handle is
    private static string? PathDragText(PathEditor editor, PathTarget dragged)
    {
        ShapeFigure figure = editor.Outline.Figures[dragged.Figure];
        ShapePoint point = figure.Segments[dragged.Index].End;
        if (dragged.Part == PathPart.Node)
            return $"x {DisplayFormat.Number(Math.Round(point.X, 2))} mm · y {DisplayFormat.Number(Math.Round(point.Y, 2))} mm";

        if (PathEditor.GetHandle(figure, dragged.Index, dragged.Part == PathPart.In) is not { } handle) return null;

        double angle = Math.Atan2(handle.Y - point.Y, handle.X - point.X) * (180 / Math.PI);
        return $"length {DisplayFormat.Number(Math.Round(point.DistanceTo(handle), 2))} mm · angle {DisplayFormat.Number(Math.Round(angle, 1))}°";
    }

    private void ZoomBy(double factor) => Document.Viewport.ZoomBy(factor);

    private void CloseRewriteNotice()
    {
        _closedRewriteDocument = Document;
        _closedRewriteCount = Document.RewriteCount;
    }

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
