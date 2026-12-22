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
/// The editor: the toolbar, the opened layouts, the tools, the view of the shown one, its source and problems, the inspector and the status bar.
/// </summary>
public partial class App : IAsyncDisposable
{
    #region Constants

    // Layouts are small, but images of keyboards can be large
    private const long MAX_FILE_SIZE = 64L * 1024 * 1024;
    private const int MAX_FILES = 1000;

    private static readonly (EditorTool Tool, string Icon, string Label)[] ADD_TILES =
    [
        (EditorTool.AddLed, "led", "LED"),
        (EditorTool.AddRow, "row", "Row"),
        (EditorTool.AddColumn, "column", "Column"),
        (EditorTool.AddGrid, "grid", "Grid"),
        (EditorTool.AddRing, "ring", "Ring"),
        (EditorTool.Pen, "pen", "Shape")
    ];

    #endregion

    #region Properties & Fields

    [Inject]
    private EditorInterop Interop { get; set; } = null!;

    private EditorSession _session = null!;
    private ImmutableArray<string> _messages = [];
    private bool _dragging;
    private Dialog _dialog;
    private SnapMode _snap;
    private EditorTool _tool;

    // The shape tools have their own grid, points of a shape are rarely on the one of the LEDs. G turns it off and back on to the last one
    private SnapMode _shapeSnap = SnapMode.Off;
    private SnapMode _lastSnap = SnapMode.QuarterUnit;
    private SnapMode _lastShapeSnap = SnapMode.Millimeter;
    private BottomPanel? _bottom;

    // What the tools that add LEDs add, it is kept for the next time
    private readonly NewLeds _newLeds = new();

    // The shape drawn with the pen
    private readonly PenDrawing _pen = new();

    // The shape that is sliced, while it is
    private SliceSession? _slice;

    // The browser asks before the page is left
    private bool _isUnsaved;

    private DotNetObjectReference<App>? _self;
    private IJSObjectReference? _paste;

    private LayoutDocument? Active => _session.Active;

    // Editing a shape ends with the selection of its LED, slicing if another layout is shown or the LED changed
    private EditorTool Tool => _tool switch
    {
        EditorTool.EditShape when Active is not { CanEdit: true, Selection: [_] } => EditorTool.Select,
        EditorTool.Slice when _slice?.IsValidFor(Active) != true => EditorTool.Select,
        EditorTool.EditOutline when Active is not { CanEdit: true } => EditorTool.Select,
        _ => _tool
    };

    private bool IsShapeTool => Tool is EditorTool.EditShape or EditorTool.Pen or EditorTool.Slice or EditorTool.EditOutline;

    // The grid of the tool in use
    private SnapMode Snap => IsShapeTool ? _shapeSnap : _snap;

    // Drawn anew with every change, the LEDs are placed like the layout does
    private ImmutableArray<LedLayout> Preview => (_tool.GetNewLedsKind() != null) && (Active?.View is { } view) ? _newLeds.CreatePreview(view.Unit) : [];

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void OnInitialized() => _session = new EditorSession(Interop);

    /// <inheritdoc />
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            _self = DotNetObjectReference.Create(this);
            _paste = await Interop.AttachPasteAsync(_self);
        }

        bool isUnsaved = _session.Documents.Any(x => x.IsModified);
        if (isUnsaved == _isUnsaved) return;

        _isUnsaved = isUnsaved;
        await Interop.WarnOnLeaveAsync(isUnsaved);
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

    private void Activate(LayoutDocument document) => _session.Activate(document);

    private async Task CloseAsync(LayoutDocument document)
    {
        if (document.IsModified && !await Interop.ConfirmAsync($"Close '{document.Name}'? It was not downloaded in its current state.")) return;

        _session.Close(document);
        if (Active == null)
            _tool = EditorTool.Select;
    }

    // The tools that add LEDs start in the middle of the view, a shape is edited if the selected LED has one
    private void SetTool(EditorTool tool)
    {
        if ((tool == EditorTool.Pen) && (Active is not { CanEdit: true })) return;

        // A shape that is not added is dropped with the pen, cuts with slicing
        if (tool != EditorTool.Pen) _pen.Clear();
        _pen.IsOutline = false;
        if (tool != EditorTool.Slice) _slice = null;

        if (tool == EditorTool.EditOutline)
        {
            if (Active is not { CanEdit: true, View: { } view }) return;

            if (PathEditor.GetOutline(view) == null)
            {
                _messages = ["error: The path of the outline of the device has errors, it cannot be edited in the view before they are fixed."];
                return;
            }
        }

        if (tool is EditorTool.EditShape or EditorTool.Slice)
        {
            if (Active is not { CanEdit: true, Selection: [{ } led] } document) return;

            if (PathEditor.GetOutline(led) == null)
            {
                _messages = [$"error: The path of '{led.Id}' has errors, it cannot be edited in the view before they are fixed."];
                return;
            }

            if (tool == EditorTool.Slice)
                _slice = SliceSession.Create(document, led);
        }

        if (tool.GetNewLedsKind() is { } kind)
        {
            if (Active is not { CanEdit: true } document) return;

            if (_tool.GetNewLedsKind() == null)
                (_newLeds.X, _newLeds.Y) = AddPosition(document);

            _newLeds.Kind = kind;
        }

        _tool = tool;
    }

    // A click of a tool that adds LEDs, on the grid
    private void Place((double X, double Y) position)
    {
        if (Active?.View is { } view)
            (_newLeds.X, _newLeds.Y) = FormatPosition(position.X, position.Y, view.Unit);
    }

    // Called after the layout or the selection changed, a change that could not be made says why
    private void Edited(string? error)
    {
        if (error != null)
            _messages = [$"error: {error}"];
    }

    // The outline of the device is drawn with the pen
    private void DrawOutline()
    {
        SetTool(EditorTool.Pen);
        if (_tool == EditorTool.Pen) _pen.IsOutline = true;
    }

    // The drawn shape becomes a LED, it is selected, or the outline of the device
    private void AddPenShape()
    {
        if (Active is not { } document) return;

        string? error;
        if (_pen.IsOutline)
            error = _pen.ToOutline() is { } outline && _pen.IsClosed ? PathEditor.ApplyToDevice(document, outline) : "Close the shape first, click its first point or press Enter.";
        else if (_pen.CreateLed(out error) is { } led)
            error = document.Add([led]);

        _pen.Error = error;
        if (error != null) return;

        _pen.Clear();
        _pen.Id = "";
        _tool = EditorTool.Select;
    }

    // The pieces replace the sliced LED and are selected
    private void ApplySlice()
    {
        if ((Active is not { } document) || (_slice is not { } slice) || !slice.IsValidFor(document)) return;

        ImmutableArray<LedLayout> leds = slice.CreateLeds(out string? error);
        error ??= document.Split(slice.LedId, leds);

        slice.ApplyError = error;
        if (error != null) return;

        _slice = null;
        _tool = EditorTool.Select;
    }

    // The added LEDs are selected, the next ones get other ids
    private void Added(string? error)
    {
        _tool = EditorTool.Select;
        _newLeds.Ids = "";
        Active?.ShowSelection();
        Edited(error);
    }

    // The middle of the view on the grid
    private (string X, string Y) AddPosition(LayoutDocument document)
    {
        Viewport viewport = document.Viewport;
        (double x, double y) = viewport.IsPlaced ? viewport.ToLayout(viewport.Width / 2, viewport.Height / 2) : (0, 0);
        return FormatPosition(x, y, document.View?.Unit ?? new Size(1, 1));
    }

    // Without a grid on whole mm, nobody places LEDs more exactly with the mouse
    private (string X, string Y) FormatPosition(double x, double y, Size unit)
    {
        SnapMode mode = _snap == SnapMode.Off ? SnapMode.Millimeter : _snap;
        return (LengthText.Format(Snapping.Snap(x, unit.Width, mode), unit.Width), LengthText.Format(Snapping.Snap(y, unit.Height, mode), unit.Height));
    }

    private void SetSnap(SnapMode mode)
    {
        if (IsShapeTool)
        {
            _shapeSnap = mode;
            if (mode != SnapMode.Off) _lastShapeSnap = mode;
        }
        else
        {
            _snap = mode;
            if (mode != SnapMode.Off) _lastSnap = mode;
        }
    }

    private void ToggleSnap() => SetSnap(Snap != SnapMode.Off ? SnapMode.Off : IsShapeTool ? _lastShapeSnap : _lastSnap);

    private void SelectProblem(LayoutProblem problem) => Active?.Select(problem);

    private void ShowProblems() => _bottom?.ShowProblems();

    // The answer of an AI replaces the shown layout, undo gets it back
    private void ReplaceWithAnswer(string layout)
    {
        _dialog = Dialog.None;
        _messages = [];
        Active?.SetText(layout);
    }

    private static string Count(int count, string name) => count == 1 ? $"1 {name}" : $"{count} {name}s";

    private static string StatusText(LayoutDocument document)
    {
        string type = document.Layout is { Type: not RGBDeviceType.None } layout ? layout.Type.ToString() : "Device";
        string text = $"{type} · {Count(document.View?.Leds.Length ?? 0, "LED")}";
        if (document.Variants.Length <= 1) return text;

        return document.Variant == KeyboardLayoutType.Unknown ? $"{text} · base" : $"{text} · {document.Variant} variant";
    }

    private string ToolHint(LayoutDocument document)
        => Tool switch
        {
            EditorTool.EditShape or EditorTool.EditOutline => "Drag: points and handles · Double-click a line: add a point · Del: remove the point · C: corner or smooth · Alt: no grid · Esc: done",
            EditorTool.Select when document.CanEdit => "Drag: move · Double-click: edit the shape · Alt: no grid · Arrows: nudge · Shift + click: select more",
            EditorTool.Select => "Click a LED to see it",
            EditorTool.Pan => "Drag: pan · Wheel: zoom",
            EditorTool.Measure => "Drag: measure · Esc: back to selecting",
            EditorTool.Slice => "Drag across the shape: cut · Drag an end: move it · Click a cut and Del: remove it · Alt: no grid · Enter: slice · Esc: cancel",
            EditorTool.Pen => "Click: corner · Drag: smooth point · Click the first point or Enter: close · Backspace: undo a point · Alt: no grid · Esc: start over",
            _ => "Click in the view to place the new LEDs · Esc: back to selecting"
        };

    private async Task DownloadAsync()
    {
        if (Active is not { } document) return;

        await Interop.DownloadAsync(document.FileName, document.Text);
        document.MarkAsSaved();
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
        Ai,
        Help
    }
}
