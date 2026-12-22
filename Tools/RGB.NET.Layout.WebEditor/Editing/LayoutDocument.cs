using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text;
using RGB.NET.Core;
using RGB.NET.Layout.Authoring;

namespace RGB.NET.Layout.WebEditor.Editing;

/// <summary>
/// Represents where a <see cref="LayoutDocument"/> comes from.
/// </summary>
public enum LayoutOrigin
{
    /// <summary>
    /// A layout in the JSON format, opened as it is.
    /// </summary>
    Json,

    /// <summary>
    /// Converted from the deprecated XML format.
    /// </summary>
    Xml,

    /// <summary>
    /// Imported from keyboard-layout-editor.com.
    /// </summary>
    Kle,

    /// <summary>
    /// Created from a preset.
    /// </summary>
    Preset
}

/// <summary>
/// Represents a layout opened in the editor: its text in the JSON format, the layout loaded from it and what is shown of it.
/// </summary>
public sealed class LayoutDocument
{
    #region Constants

    // Enough to go back a long way, the texts are small
    private const int MAX_UNDO = 200;

    private const string CANNOT_EDIT = "The layout has errors, it cannot be changed before they are fixed.";

    // Typing is undone in steps of everything typed between two other changes
    private const string TYPED = "typed";

    #endregion

    #region Properties & Fields

    private readonly ImageLibrary _images;
    private readonly string? _fileName;
    private readonly List<Snapshot> _undo = [];
    private readonly List<Snapshot> _redo = [];
    private string? _lastMerge;

    // The text of the opened or last downloaded file, null if there is none
    private string? _savedText;

    private KeyboardLayoutType _variant;
    private string? _imageSet;
    private DeviceLayout? _view;
    private LayoutScene? _scene;
    private LayoutScene? _lastScene;

    /// <summary>
    /// Gets the name shown for the document.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets where the document comes from.
    /// </summary>
    public LayoutOrigin Origin { get; }

    /// <summary>
    /// Gets what the document was made from, like the converted files. <c>null</c> for a JSON layout.
    /// </summary>
    public string? Note { get; }

    /// <summary>
    /// Gets the layout in the JSON format, as it is downloaded. Changes write it anew.
    /// </summary>
    public string Text { get; private set; }

    /// <summary>
    /// Gets a value indicating whether closing the layout would lose something: it was changed since it was opened or downloaded, or it is new, pasted or converted and was never downloaded.
    /// </summary>
    public bool IsModified => !string.Equals(Text, _savedText, StringComparison.Ordinal);

    /// <summary>
    /// Gets a value indicating whether a change in the view wrote the text anew and lost something of it, like comments, the formatting or rings.
    /// Undoing the change gets it back.
    /// </summary>
    public bool IsRewritten { get; private set; }

    /// <summary>
    /// Gets how often a change in the view lost something of the text, a notice about it closed before is shown again after each one.
    /// </summary>
    public int RewriteCount { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the layout can be changed, it cannot if it has errors.
    /// </summary>
    public bool CanEdit => Layout != null;

    /// <summary>
    /// Gets a value indicating whether there is a change to undo.
    /// </summary>
    public bool CanUndo => _undo.Count > 0;

    /// <summary>
    /// Gets a value indicating whether there is an undone change to redo.
    /// </summary>
    public bool CanRedo => _redo.Count > 0;

    /// <summary>
    /// Gets the layout loaded from the <see cref="Text"/>, <c>null</c> if it has errors.
    /// </summary>
    public DeviceLayout? Layout { get; private set; }

    /// <summary>
    /// Gets the problems of the <see cref="Text"/>.
    /// </summary>
    public ImmutableArray<LayoutProblem> Problems { get; private set; } = [];

    /// <summary>
    /// Gets what was not taken over as it is when the document was imported or converted. The positions are the ones of the imported file.
    /// </summary>
    public ImmutableArray<LayoutProblem> ImportProblems { get; }

    /// <summary>
    /// Gets the name of the file the document is downloaded as.
    /// </summary>
    public string FileName => _fileName ?? LayoutFiles.GetFileName(string.IsNullOrWhiteSpace(Layout?.Model) ? Name : Layout.Model);

    /// <summary>
    /// Gets the variants that can be shown, <see cref="KeyboardLayoutType.Unknown"/> is the layout without a variant.
    /// </summary>
    public ImmutableArray<KeyboardLayoutType> Variants { get; private set; } = [KeyboardLayoutType.Unknown];

    /// <summary>
    /// Gets or sets the variant that is shown. Variants the layout does not have show the layout without a variant.
    /// </summary>
    public KeyboardLayoutType Variant
    {
        get => _variant;
        set
        {
            value = Variants.Contains(value) ? value : KeyboardLayoutType.Unknown;
            if (_variant == value) return;

            _variant = value;
            _view = null;
            _scene = null;
        }
    }

    /// <summary>
    /// Gets the keys of the images of the layout and its LEDs, like "DE".
    /// </summary>
    public ImmutableArray<string> ImageSets { get; private set; } = [];

    /// <summary>
    /// Gets or sets the key of the images that are shown. <c>null</c> shows the default images.
    /// </summary>
    public string? ImageSet
    {
        get => _imageSet;
        set
        {
            value = (value != null) && ImageSets.Contains(value) ? value : null;
            if (_imageSet == value) return;

            _imageSet = value;
            _scene = null;
        }
    }

    /// <summary>
    /// Gets the paths of every image the layout uses.
    /// </summary>
    public ImmutableArray<string> Images { get; private set; } = [];

    /// <summary>
    /// Gets the paths of the images the layout uses that are not opened.
    /// </summary>
    public IEnumerable<string> MissingImages => Images.Where(x => _images.Resolve(x) == null);

    /// <summary>
    /// Gets the ids of the selected LEDs, also of the ones the shown variant does not have.
    /// </summary>
    public ImmutableArray<string> SelectedLeds { get; private set; } = [];

    /// <summary>
    /// Gets the selected LEDs the shown variant has, in the order of the variant.
    /// </summary>
    public ImmutableArray<LedLayout> Selection
    {
        get
        {
            if ((View is not { } view) || SelectedLeds.IsEmpty) return [];

            HashSet<string> selected = new(SelectedLeds, StringComparer.OrdinalIgnoreCase);
            return [.. view.Leds.Where(x => selected.Contains(x.Id))];
        }
    }

    /// <summary>
    /// Gets the layout with the shown variant applied, <c>null</c> if the layout has errors.
    /// </summary>
    public DeviceLayout? View => _view ??= Layout?.GetVariant(_variant);

    /// <summary>
    /// Gets what is drawn of the shown variant, <c>null</c> if the layout has errors.
    /// </summary>
    public LayoutScene? Scene
    {
        get
        {
            if ((_scene == null) && (Layout != null) && (View is { } view))
                _lastScene = _scene = LayoutScene.Create(view, LayoutDrawing.GetMarkedLeds(Layout, _variant, Problems), _images, _imageSet);

            return _scene;
        }
    }

    /// <summary>
    /// Gets what was drawn the last time the layout had no errors, shown while a typed text has some. <c>null</c> if it never had none.
    /// </summary>
    public LayoutScene? LastScene => Scene ?? _lastScene;

    /// <summary>
    /// Gets where the view is and how far it is zoomed.
    /// </summary>
    public Viewport Viewport { get; } = new();

    #endregion

    #region Constructors

    internal LayoutDocument(string name, LayoutOrigin origin, string text, string? fileName, string? note, ImmutableArray<LayoutProblem> importProblems, ImageLibrary images)
    {
        Name = name;
        Origin = origin;
        Text = text;
        _savedText = (origin == LayoutOrigin.Json) && (fileName != null) ? text : null;
        Note = note;
        ImportProblems = importProblems;
        _fileName = fileName;
        _images = images;

        Check();
    }

    #endregion

    #region Methods

    /// <summary>
    /// Selects the LED of a problem and shows the variant the problem is in.
    /// </summary>
    /// <param name="problem">The problem.</param>
    public void Select(LayoutProblem problem)
    {
        ArgumentNullException.ThrowIfNull(problem);

        if (Layout == null) return;

        if (problem.Variant != KeyboardLayoutType.Unknown)
            Variant = problem.Variant;
        else if ((problem.Led != null) && Layout.Variants.TryGetValue(_variant, out LayoutVariant? variant)
              && (variant.Leds.Any(x => string.Equals(x.Id, problem.Led, StringComparison.OrdinalIgnoreCase))
               || variant.RemovedLeds.Contains(problem.Led, StringComparer.OrdinalIgnoreCase)))
            // The shown variant replaces the LED of the problem
            Variant = KeyboardLayoutType.Unknown;

        if (problem.Led == null) return;

        Select([problem.Led]);
        ShowSelection();
    }

    /// <summary>
    /// Selects LEDs, only them.
    /// </summary>
    /// <param name="ids">The ids of the LEDs.</param>
    public void Select(IEnumerable<string> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);

        SelectedLeds = [.. ids.Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// Adds LEDs to the selection.
    /// </summary>
    /// <param name="ids">The ids of the LEDs.</param>
    public void AddToSelection(IEnumerable<string> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);

        Select(SelectedLeds.Concat(ids));
    }

    /// <summary>
    /// Selects a LED if it is not selected and deselects it if it is.
    /// </summary>
    /// <param name="id">The id of the LED.</param>
    public void ToggleSelection(string id)
    {
        ArgumentNullException.ThrowIfNull(id);

        Select(SelectedLeds.Contains(id, StringComparer.OrdinalIgnoreCase)
                   ? SelectedLeds.Where(x => !string.Equals(x, id, StringComparison.OrdinalIgnoreCase))
                   : SelectedLeds.Append(id));
    }

    /// <summary>
    /// Selects every LED of the shown variant.
    /// </summary>
    public void SelectAll() => Select(View?.Leds.Select(x => x.Id) ?? []);

    /// <summary>
    /// Moves the view to the selected LED if it is not completely visible. Several selected LEDs do not move it.
    /// </summary>
    public void ShowSelection()
    {
        if (Selection is [{ } led])
            Viewport.Show(new Rectangle(led.X, led.Y, Math.Max(led.Width, 1), Math.Max(led.Height, 1)));
    }

    /// <summary>
    /// Gets where a LED of the shown variant is defined.
    /// </summary>
    /// <param name="id">The id of the LED.</param>
    /// <returns>Where the LED is defined, <c>null</c> if the variant does not have it or the layout has errors.</returns>
    public LedSource? GetSource(string id) => Layout == null ? null : LayoutChanges.GetSource(Layout, _variant, id);

    /// <summary>
    /// Moves the selected LEDs.
    /// </summary>
    /// <param name="x">The horizontal distance in mm.</param>
    /// <param name="y">The vertical distance in mm.</param>
    /// <param name="isStep"><c>true</c> if this is a step of a move that is undone as one, like with the arrow keys.</param>
    /// <returns>The reason the LEDs cannot be moved, <c>null</c> if they were.</returns>
    public string? Move(double x, double y, bool isStep = false)
    {
        ImmutableArray<string> ids = [.. Selection.Select(led => led.Id)];
        if (ids.IsEmpty) return null;

        return Apply(layout => LayoutChanges.Move(layout, _variant, ids, x, y), isStep ? $"move:{_variant}:{string.Join('/', ids)}" : null);
    }

    /// <summary>
    /// Changes the selected LEDs.
    /// </summary>
    /// <param name="change">Changes a LED.</param>
    /// <returns>The reason the LEDs cannot be changed, <c>null</c> if they were.</returns>
    public string? ChangeSelection(Action<LedDraft> change)
    {
        ArgumentNullException.ThrowIfNull(change);

        ImmutableArray<string> ids = [.. Selection.Select(x => x.Id)];
        if (ids.IsEmpty) return null;

        return Apply(layout => LayoutChanges.ChangeLeds(layout, _variant, ids, change));
    }

    /// <summary>
    /// Changes the values of the layout, not its LEDs.
    /// </summary>
    /// <param name="change">Changes the values.</param>
    /// <returns>The reason the layout cannot be changed, <c>null</c> if it was.</returns>
    public string? ChangeDevice(Action<DeviceDraft> change)
    {
        ArgumentNullException.ThrowIfNull(change);

        return Apply(layout => LayoutChanges.Change(layout, change));
    }

    /// <summary>
    /// Changes the id of the selected LED, in the layout and in every variant.
    /// </summary>
    /// <param name="newId">The new id.</param>
    /// <returns>The reason the id cannot be changed, <c>null</c> if it was.</returns>
    public string? Rename(string newId)
    {
        ArgumentNullException.ThrowIfNull(newId);

        if (Layout is not { } layout) return CANNOT_EDIT;
        if (Selection is not [{ } led]) return "Select one LED to change its id.";

        newId = newId.Trim();
        if (newId.Length == 0) return "The id cannot be empty.";
        if (string.Equals(newId, led.Id, StringComparison.Ordinal)) return null;

        if (!string.Equals(newId, led.Id, StringComparison.OrdinalIgnoreCase)
         && (GetLeds(layout).FirstOrDefault(x => string.Equals(x.Id, newId, StringComparison.OrdinalIgnoreCase)) is { } existing))
            return $"There already is a LED '{existing.Id}'.";

        string? error = Apply(x => LayoutChanges.Rename(x, led.Id, newId));
        if (error == null)
            Select(SelectedLeds.Select(x => string.Equals(x, led.Id, StringComparison.OrdinalIgnoreCase) ? newId : x));

        return error;
    }

    /// <summary>
    /// Adds LEDs to the shown variant, or to the layout itself, and selects them.
    /// </summary>
    /// <param name="leds">The LEDs.</param>
    /// <returns>The reason the LEDs cannot be added, <c>null</c> if they were.</returns>
    public string? Add(IEnumerable<LedLayout> leds)
    {
        ArgumentNullException.ThrowIfNull(leds);

        if (View is not { } view) return CANNOT_EDIT;

        ImmutableArray<LedLayout> added = [.. leds];
        if (added.IsEmpty) return null;

        HashSet<string> ids = new(view.Leds.Select(x => x.Id), StringComparer.OrdinalIgnoreCase);
        string[] taken = [.. added.Select(x => x.Id).Where(x => !ids.Add(x))];
        if (taken.Length > 0) return $"There already {(taken.Length == 1 ? "is a LED" : "are LEDs")} {string.Join(", ", taken.Distinct(StringComparer.OrdinalIgnoreCase).Select(x => $"'{x}'"))}.";

        string? error = Apply(layout => LayoutChanges.Add(layout, _variant, added));
        if (error == null)
            Select(added.Select(x => x.Id));

        return error;
    }

    /// <summary>
    /// Replaces a LED of the shown variant by others where it is defined, like the pieces of a sliced shape, and selects them.
    /// </summary>
    /// <param name="id">The id of the replaced LED.</param>
    /// <param name="leds">The new LEDs, one of them can have the id of the replaced one.</param>
    /// <returns>The reason the LED cannot be replaced, <c>null</c> if it was.</returns>
    public string? Split(string id, IEnumerable<LedLayout> leds)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(leds);

        if (Layout is not { } layout) return CANNOT_EDIT;
        if (GetSource(id) == null) return $"There is no LED '{id}'.";

        ImmutableArray<LedLayout> added = [.. leds];
        if (added.IsEmpty) return "There are no LEDs to replace it with.";

        HashSet<string> ids = new(GetLeds(layout).Select(x => x.Id).Where(x => !string.Equals(x, id, StringComparison.OrdinalIgnoreCase)), StringComparer.OrdinalIgnoreCase);
        string[] taken = [.. added.Select(x => x.Id).Where(x => !ids.Add(x)).Distinct(StringComparer.OrdinalIgnoreCase)];
        if (taken.Length > 0) return $"There already {(taken.Length == 1 ? "is a LED" : "are LEDs")} {string.Join(", ", taken.Select(x => $"'{x}'"))}.";

        string? error = Apply(x => LayoutChanges.Split(x, _variant, id, added));
        if (error == null)
            Select(added.Select(x => x.Id));

        return error;
    }

    /// <summary>
    /// Removes the selected LEDs from the shown variant, or deletes them from the layout itself.
    /// </summary>
    /// <returns>The reason the LEDs cannot be removed, <c>null</c> if they were.</returns>
    public string? Delete()
    {
        ImmutableArray<string> ids = [.. Selection.Select(x => x.Id)];
        if (ids.IsEmpty) return null;

        string? error = Apply(layout => LayoutChanges.Remove(layout, _variant, ids));
        if (error == null)
            Select([]);

        return error;
    }

    /// <summary>
    /// Gives the shown variant own copies of the selected LEDs of the layout, so they can be changed for the variant only.
    /// </summary>
    /// <returns>The reason the LEDs cannot be copied, <c>null</c> if they were.</returns>
    public string? ReplaceInVariant()
    {
        ImmutableArray<string> ids = [.. Selection.Select(x => x.Id)];
        return ids.IsEmpty || (_variant == KeyboardLayoutType.Unknown) ? null : Apply(layout => LayoutChanges.Replace(layout, _variant, ids));
    }

    /// <summary>
    /// Deletes the own LEDs of the shown variant that are selected and replace LEDs of the layout, so the variant shows the ones of the layout again.
    /// </summary>
    /// <returns>The reason the LEDs cannot be deleted, <c>null</c> if they were.</returns>
    public string? RestoreFromBase()
    {
        ImmutableArray<string> ids = [.. Selection.Select(x => x.Id)];
        return ids.IsEmpty || (_variant == KeyboardLayoutType.Unknown) ? null : Apply(layout => LayoutChanges.Restore(layout, _variant, ids));
    }

    /// <summary>
    /// Marks the <see cref="Text"/> as saved, after it was downloaded.
    /// </summary>
    public void MarkAsSaved() => _savedText = Text;

    /// <summary>
    /// Undoes the last change.
    /// </summary>
    public void Undo() => Step(_undo, _redo);

    /// <summary>
    /// Replaces the text, like when it is edited. It is checked again, the layout is <c>null</c> while the text has errors.
    /// </summary>
    /// <param name="text">The new text.</param>
    /// <param name="isTyped"><c>true</c> if the text is typed, changes one after the other are undone as one.</param>
    public void SetText(string text, bool isTyped = false)
    {
        ArgumentNullException.ThrowIfNull(text);

        Replace(text, IsRewritten, isTyped ? TYPED : null);
    }

    /// <summary>
    /// Redoes the last undone change.
    /// </summary>
    public void Redo() => Step(_redo, _undo);

    private void Step(List<Snapshot> from, List<Snapshot> to)
    {
        if (from.Count == 0) return;

        to.Add(new Snapshot(Text, IsRewritten));
        (Text, IsRewritten) = from[^1];
        from.RemoveAt(from.Count - 1);
        _lastMerge = null;
        Check();
    }

    private void Replace(string text, bool isRewritten, string? merge)
    {
        if (string.Equals(text, Text, StringComparison.Ordinal)) return;

        if ((merge == null) || !string.Equals(merge, _lastMerge, StringComparison.Ordinal))
        {
            _undo.Add(new Snapshot(Text, IsRewritten));
            if (_undo.Count > MAX_UNDO) _undo.RemoveAt(0);
        }

        _redo.Clear();
        _lastMerge = merge;
        Text = text;
        IsRewritten = isRewritten;
        Check();
    }

    /// <summary>
    /// Changes the layout and writes the text anew.
    /// </summary>
    /// <param name="change">Changes the layout.</param>
    /// <param name="merge">Changes with the same key one after the other are undone as one. <c>null</c> to undo the change on its own.</param>
    /// <returns>The reason the layout cannot be changed, <c>null</c> if it was.</returns>
    private string? Apply(Func<DeviceLayout, DeviceLayout> change, string? merge = null)
    {
        if (Layout is not { } layout) return CANNOT_EDIT;

        string text;
        bool isLost;
        try
        {
            text = Write(change(layout));

            // Something of a text the editor did not write is lost, like comments. Other line endings are no loss
            isLost = !string.Equals(Write(layout).ReplaceLineEndings("\n"), Text.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
        {
            return ex.Message;
        }

        if (!string.Equals(text, Text, StringComparison.Ordinal))
        {
            Replace(text, IsRewritten || isLost, merge);
            if (isLost) RewriteCount++;
        }

        return null;
    }

    private static string Write(DeviceLayout layout)
    {
        using MemoryStream stream = new();
        DeviceLayoutSerializer.Save(layout, stream);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>
    /// Loads and checks the <see cref="Text"/> again, for example after images were opened.
    /// </summary>
    internal void Check()
    {
        // Images are only checked once some are opened, every image is missing before
        LayoutCheckResult result = LayoutChecker.Check(Encoding.UTF8.GetBytes(Text), _fileName ?? Name, _images.Count > 0 ? x => _images.Resolve(x) != null : null);
        Layout = result.Layout;
        Problems = result.Problems;

        Variants = Layout == null ? [KeyboardLayoutType.Unknown] : [KeyboardLayoutType.Unknown, .. Layout.Variants.Keys.Order()];
        ImageSets = Layout == null
                        ? []
                        : [.. GetLeds(Layout).SelectMany(x => x.Images.Keys).Concat(Layout.Images.Keys).Concat(Layout.Variants.Values.SelectMany(x => x.Images.Keys))
                                             .Distinct(StringComparer.Ordinal).Order(StringComparer.OrdinalIgnoreCase)];
        Images = Layout == null
                     ? []
                     : [.. GetLeds(Layout).SelectMany(x => x.Images.Values.Prepend(x.Image)).Concat(Layout.Images.Values.Prepend(Layout.Image))
                                          .Concat(Layout.Variants.Values.SelectMany(x => x.Images.Values.Prepend(x.Image)))
                                          .OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)];

        // Kept while the text has errors, they are back once those are fixed
        if (Layout != null)
        {
            if (!Variants.Contains(_variant)) _variant = KeyboardLayoutType.Unknown;
            if ((_imageSet != null) && !ImageSets.Contains(_imageSet)) _imageSet = null;
        }

        _view = null;
        _scene = null;
    }

    private static IEnumerable<LedLayout> GetLeds(DeviceLayout layout) => layout.Leds.Concat(layout.Variants.Values.SelectMany(x => x.Leds));

    #endregion

    // A text to go back to and whether it lost something of the text before it
    private readonly record struct Snapshot(string Text, bool IsRewritten);
}
