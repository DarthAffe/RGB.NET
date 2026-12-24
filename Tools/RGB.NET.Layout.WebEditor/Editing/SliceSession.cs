using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using RGB.NET.Core;
using RGB.NET.Layout.Authoring.Shapes;

namespace RGB.NET.Layout.WebEditor.Editing;

/// <summary>
/// Represents what of a slicing is pointed at, named like "cut:2:a" or "piece:3" in the view.
/// </summary>
/// <param name="IsPiece"><c>true</c> for a piece, <c>false</c> for a cut.</param>
/// <param name="Index">The index of the cut or piece.</param>
/// <param name="End">The end of a cut, 'a' or 'b'. <c>null</c> for the cut itself or a piece.</param>
public readonly record struct SliceTarget(bool IsPiece, int Index, char? End = null)
{
    #region Properties & Fields

    /// <summary>
    /// Gets the name the view gives the target.
    /// </summary>
    public string Name => IsPiece ? string.Create(CultureInfo.InvariantCulture, $"piece:{Index}")
                        : End is { } end ? string.Create(CultureInfo.InvariantCulture, $"cut:{Index}:{end}")
                        : string.Create(CultureInfo.InvariantCulture, $"cut:{Index}");

    #endregion

    #region Methods

    /// <summary>
    /// Gets the target by its name in the view.
    /// </summary>
    /// <param name="name">The name, like "cut:2:a".</param>
    /// <returns>The target, <c>null</c> if the name is no part of a slicing.</returns>
    public static SliceTarget? Parse(string? name)
    {
        string[] parts = name?.Split(':') ?? [];
        if ((parts.Length is < 2 or > 3) || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int index)) return null;

        return (parts[0], parts.Length == 3 ? parts[2] : null) switch
        {
            ("piece", null) => new SliceTarget(true, index),
            ("cut", null) => new SliceTarget(false, index),
            ("cut", "a" or "b") => new SliceTarget(false, index, parts[2][0]),
            _ => null
        };
    }

    #endregion
}

/// <summary>
/// Slices the shape of a LED into LEDs: cuts are dragged across it, the pieces are numbered and get ids counted up from a first one.
/// Applied the pieces replace the LED, each with its box fitted to it.
/// </summary>
public sealed class SliceSession
{
    #region Properties & Fields

    private readonly LayoutDocument _document;
    private readonly LedLayout _led;
    private readonly List<(ShapePoint A, ShapePoint B)> _cuts = [];
    private readonly List<int> _clicked = [];
    private readonly Dictionary<int, string> _typedIds = [];

    // The dragged cut, its end and where it was
    private int _draggedCut = -1;
    private char _draggedEnd;
    private (ShapePoint A, ShapePoint B)? _before;
    private Size _unit;
    private SnapMode _mode;

    private string _firstId;

    /// <summary>
    /// Gets the id of the sliced LED.
    /// </summary>
    public string LedId => _led.Id;

    /// <summary>
    /// Gets the shape of the LED in mm.
    /// </summary>
    public ShapeOutline Outline { get; }

    /// <summary>
    /// Gets a value indicating whether the LED has images or data, the pieces do not take them over.
    /// </summary>
    public bool HasImagesOrData { get; }

    /// <summary>
    /// Gets the cuts in mm.
    /// </summary>
    public IReadOnlyList<(ShapePoint A, ShapePoint B)> Cuts => _cuts;

    /// <summary>
    /// Gets or sets the selected cut, <c>null</c> if none is selected.
    /// </summary>
    public int? SelectedCut { get; set; }

    /// <summary>
    /// Gets a value indicating whether a cut or one of its ends is dragged.
    /// </summary>
    public bool IsDragging => _draggedCut >= 0;

    /// <summary>
    /// Gets the pieces in mm, ordered along the shape: left to right if it is wider than high, top to bottom otherwise.
    /// </summary>
    public ImmutableArray<ShapeOutline> Pieces { get; private set; } = [];

    /// <summary>
    /// Gets the reason the shape cannot be sliced like this, like a cut that ends inside it. <c>null</c> if it can.
    /// </summary>
    public string? Error { get; private set; }

    /// <summary>
    /// Gets the number of each piece, the position of its id: 0 gets the first id.
    /// </summary>
    public ImmutableArray<int> Numbers { get; private set; } = [];

    /// <summary>
    /// Gets the id of each piece.
    /// </summary>
    public ImmutableArray<string> Ids { get; private set; } = [];

    /// <summary>
    /// Gets or sets the id of the first piece, the others are counted up from it: Mouse3 is followed by Mouse4. Typed ids are kept.
    /// </summary>
    public string FirstId
    {
        get => _firstId;
        set
        {
            _firstId = value;
            UpdateIds();
        }
    }

    /// <summary>
    /// Gets a value indicating whether clicked pieces get the next number.
    /// </summary>
    public bool IsNumbering { get; private set; }

    /// <summary>
    /// Gets or sets the reason the pieces could not be made LEDs, <c>null</c> if there is none.
    /// </summary>
    public string? ApplyError { get; set; }

    #endregion

    #region Constructors

    private SliceSession(LayoutDocument document, LedLayout led, ShapeOutline outline)
    {
        _document = document;
        _led = led;
        Outline = outline;
        HasImagesOrData = (led.Image != null) || !led.Images.IsEmpty || (led.CustomData != null);
        _firstId = led.Id;
        Update();
    }

    #endregion

    #region Methods

    /// <summary>
    /// Starts slicing the shape of a LED.
    /// </summary>
    /// <param name="document">The layout of the LED.</param>
    /// <param name="led">The LED.</param>
    /// <returns>The slicing, <c>null</c> if the path of the LED is invalid.</returns>
    public static SliceSession? Create(LayoutDocument document, LedLayout led)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(led);

        return PathEditor.GetOutline(led) is { } outline ? new SliceSession(document, led, outline) : null;
    }

    /// <summary>
    /// Checks if the slicing can go on: its layout is shown and the LED still has the shape and the position the cuts were made for.
    /// </summary>
    /// <param name="shown">The shown layout.</param>
    /// <returns><c>true</c> if the slicing fits the shown layout; otherwise, <c>false</c>.</returns>
    public bool IsValidFor(LayoutDocument? shown)
        => (shown == _document)
        && (shown.View?.Leds.FirstOrDefault(x => string.Equals(x.Id, _led.Id, StringComparison.OrdinalIgnoreCase)) is { } led)
        && ((led.X, led.Y, led.Width, led.Height, led.Shape, led.ShapeData) == (_led.X, _led.Y, _led.Width, _led.Height, _led.Shape, _led.ShapeData));

    /// <summary>
    /// Starts dragging a new cut or an end of one.
    /// </summary>
    /// <param name="target">The end of a cut, <c>null</c> to draw a new cut.</param>
    /// <param name="x">The horizontal position in mm.</param>
    /// <param name="y">The vertical position in mm.</param>
    /// <param name="unit">The unit of the layout, for the grid.</param>
    /// <param name="mode">The grid the ends are put on.</param>
    /// <param name="isFree"><c>true</c> to ignore the grid.</param>
    public void StartDrag(SliceTarget? target, double x, double y, Size unit, SnapMode mode, bool isFree)
    {
        _unit = unit;
        _mode = mode;

        if (target is { IsPiece: false, End: { } end } cut && (cut.Index >= 0) && (cut.Index < _cuts.Count))
        {
            _draggedCut = cut.Index;
            _draggedEnd = end;
            _before = _cuts[cut.Index];
        }
        else
        {
            ShapePoint start = Snap(x, y, isFree);
            _cuts.Add((start, start));
            _draggedCut = _cuts.Count - 1;
            _draggedEnd = 'b';
            _before = null;
        }

        SelectedCut = _draggedCut;
    }

    /// <summary>
    /// Updates where the dragged end is, the pieces are cut again.
    /// </summary>
    /// <param name="x">The horizontal position in mm.</param>
    /// <param name="y">The vertical position in mm.</param>
    /// <param name="isFree"><c>true</c> to ignore the grid.</param>
    public void UpdateDrag(double x, double y, bool isFree)
    {
        if (!IsDragging) return;

        ShapePoint point = Snap(x, y, isFree);
        (ShapePoint a, ShapePoint b) = _cuts[_draggedCut];
        _cuts[_draggedCut] = _draggedEnd == 'a' ? (point, b) : (a, point);
        Update();
    }

    /// <summary>
    /// Ends the drag. A new cut without length is dropped.
    /// </summary>
    /// <param name="x">The horizontal position in mm.</param>
    /// <param name="y">The vertical position in mm.</param>
    /// <param name="isFree"><c>true</c> to ignore the grid.</param>
    public void EndDrag(double x, double y, bool isFree)
    {
        if (!IsDragging) return;

        UpdateDrag(x, y, isFree);
        if ((_before == null) && (_cuts[_draggedCut].A == _cuts[_draggedCut].B))
            RemoveCut(_draggedCut);

        _draggedCut = -1;
    }

    /// <summary>
    /// Cancels the drag, a new cut is dropped and a moved end goes back.
    /// </summary>
    public void CancelDrag()
    {
        if (!IsDragging) return;

        if (_before is { } before)
            _cuts[_draggedCut] = before;
        else
            RemoveCut(_draggedCut);

        _draggedCut = -1;
        Update();
    }

    /// <summary>
    /// Removes the selected cut.
    /// </summary>
    /// <returns><c>true</c> if a cut was removed; otherwise, <c>false</c>.</returns>
    public bool RemoveSelectedCut()
    {
        if (SelectedCut is not { } index || (index >= _cuts.Count)) return false;

        RemoveCut(index);
        return true;
    }

    /// <summary>
    /// Starts giving the pieces their numbers in the order they are clicked.
    /// </summary>
    public void StartNumbering()
    {
        _clicked.Clear();
        IsNumbering = Pieces.Length > 1;
        UpdateIds();
    }

    /// <summary>
    /// Gives a clicked piece the next number while numbering, the pieces not clicked yet follow in their order.
    /// </summary>
    /// <param name="index">The index of the piece.</param>
    public void ClickPiece(int index)
    {
        if (!IsNumbering || (index < 0) || (index >= Pieces.Length) || _clicked.Contains(index)) return;

        _clicked.Add(index);
        if (_clicked.Count >= (Pieces.Length - 1)) IsNumbering = false;
        UpdateIds();
    }

    /// <summary>
    /// Sets the id of a piece, it is kept until the pieces change.
    /// </summary>
    /// <param name="index">The index of the piece.</param>
    /// <param name="id">The id, empty counts it up from the first id again.</param>
    public void SetId(int index, string id)
    {
        ArgumentNullException.ThrowIfNull(id);

        if (string.IsNullOrWhiteSpace(id))
            _typedIds.Remove(index);
        else
            _typedIds[index] = id.Trim();

        UpdateIds();
    }

    /// <summary>
    /// Creates the LEDs of the pieces, each with its box fitted to it.
    /// </summary>
    /// <param name="error">The reason the LEDs cannot be created, like a cut that ends inside the shape or two pieces with the same id; otherwise <c>null</c>.</param>
    /// <returns>The LEDs in the order of their numbers, empty if they cannot be created.</returns>
    public ImmutableArray<LedLayout> CreateLeds(out string? error)
    {
        error = Error ?? (Pieces.Length < 2 ? "Drag cuts across the shape to slice it." : null);
        if (error != null) return [];

        string? empty = null;
        List<(int Number, LedLayout Led)> leds = [];
        for (int i = 0; i < Pieces.Length; i++)
        {
            string id = Ids[i].Trim();
            if (id.Length == 0) empty ??= $"Piece {Numbers[i] + 1} has no id.";

            if (Pieces[i].FitToBounds() is not { } fit)
            {
                error = $"Piece {Numbers[i] + 1} has no width or no height.";
                return [];
            }

            leds.Add((Numbers[i], new LedLayout
            {
                Id = id,
                X = (float)fit.Box.X,
                Y = (float)fit.Box.Y,
                Width = (float)fit.Box.Width,
                Height = (float)fit.Box.Height,
                Shape = Shape.Custom,
                ShapeData = fit.Path.ToString()
            }));
        }

        string[] duplicates = [.. leds.GroupBy(x => x.Led.Id, StringComparer.OrdinalIgnoreCase).Where(x => x.Count() > 1).Select(x => x.Key)];
        error = empty ?? (duplicates.Length > 0 ? $"More than one piece has the id {string.Join(", ", duplicates.Select(x => $"'{x}'"))}." : null);

        return error != null ? [] : [.. leds.OrderBy(x => x.Number).Select(x => x.Led)];
    }

    /// <summary>
    /// Counts up an id: the number at its end goes up, an id without one gets one.
    /// </summary>
    /// <param name="first">The first id, like Mouse3.</param>
    /// <param name="steps">How far to count, 0 is the first id itself.</param>
    /// <returns>The id, like Mouse5 for 2 steps. Empty if the first id is.</returns>
    public static string CountUp(string first, int steps)
    {
        ArgumentNullException.ThrowIfNull(first);

        string trimmed = first.Trim();
        if (trimmed.Length == 0) return trimmed;

        int digits = trimmed.Length - trimmed.TrimEnd("0123456789".ToCharArray()).Length;
        if (digits == 0) return string.Create(CultureInfo.InvariantCulture, $"{trimmed}{steps + 1}");

        // Small enough for ids, bigger numbers stay as they are
        string prefix = trimmed[..^digits];
        return long.TryParse(trimmed[^digits..], NumberStyles.None, CultureInfo.InvariantCulture, out long number)
                   ? string.Create(CultureInfo.InvariantCulture, $"{prefix}{number + steps}")
                   : trimmed;
    }

    private void RemoveCut(int index)
    {
        _cuts.RemoveAt(index);
        SelectedCut = null;
        Update();
    }

    private ShapePoint Snap(double x, double y, bool isFree)
    {
        SnapMode mode = isFree ? SnapMode.Off : _mode;
        return new ShapePoint(Snapping.Snap(x, _unit.Width, mode), Snapping.Snap(y, _unit.Height, mode));
    }

    // Cut again, new pieces lose their numbers and typed ids
    private void Update()
    {
        ImmutableArray<ShapeOutline> pieces = ShapeSlicer.Slice(Outline, [.. _cuts.Where(x => x.A != x.B)], out string? error);
        Error = error;
        if (error != null) pieces = [Outline];

        // Along the longer side of the shape
        ShapeBounds bounds = Outline.Bounds;
        Pieces = bounds.Width >= bounds.Height
                     ? [.. pieces.OrderBy(x => Center(x).X).ThenBy(x => Center(x).Y)]
                     : [.. pieces.OrderBy(x => Center(x).Y).ThenBy(x => Center(x).X)];

        if (Numbers.Length != Pieces.Length)
        {
            _clicked.Clear();
            _typedIds.Clear();
            IsNumbering = false;
        }

        UpdateIds();
    }

    private void UpdateIds()
    {
        int[] numbers = new int[Pieces.Length];
        int next = 0;
        foreach (int clicked in _clicked)
            numbers[clicked] = next++;

        for (int i = 0; i < numbers.Length; i++)
            if (!_clicked.Contains(i))
                numbers[i] = next++;

        Numbers = [.. numbers];
        Ids = [.. numbers.Select((number, i) => _typedIds.TryGetValue(i, out string? typed) ? typed : CountUp(_firstId, number))];
    }

    private static ShapePoint Center(ShapeOutline outline)
    {
        ShapeBounds bounds = outline.Bounds;
        return new ShapePoint(bounds.X + (bounds.Width / 2), bounds.Y + (bounds.Height / 2));
    }

    #endregion
}
