using System;
using System.Collections.Generic;
using System.Collections.Immutable;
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
    #region Properties & Fields

    private readonly ImageLibrary _images;
    private readonly string? _fileName;

    private KeyboardLayoutType _variant;
    private string? _imageSet;
    private DeviceLayout? _view;
    private LayoutScene? _scene;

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
    /// Gets the layout in the JSON format, as it is downloaded.
    /// </summary>
    public string Text { get; }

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
    /// Gets or sets the id of the selected LED.
    /// </summary>
    public string? SelectedLed { get; set; }

    /// <summary>
    /// Gets the selected LED in the shown variant, <c>null</c> if no LED is selected or the variant does not have it.
    /// </summary>
    public LedLayout? Selection => SelectedLed == null ? null : View?.Leds.FirstOrDefault(x => string.Equals(x.Id, SelectedLed, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Gets the layout with the shown variant applied, <c>null</c> if the layout has errors.
    /// </summary>
    public DeviceLayout? View => _view ??= Layout?.GetVariant(_variant);

    /// <summary>
    /// Gets what is drawn of the shown variant, <c>null</c> if the layout has errors.
    /// </summary>
    public LayoutScene? Scene => _scene ??= (Layout != null) && (View is { } view)
                                                ? LayoutScene.Create(view, LayoutDrawing.GetMarkedLeds(Layout, _variant, Problems), _images, _imageSet)
                                                : null;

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

        if (problem.Led != null)
            SelectedLed = problem.Led;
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
        ImageSets = Layout == null ? [] : [.. GetLeds(Layout).SelectMany(x => x.Images.Keys).Concat(Layout.Images.Keys).Distinct(StringComparer.Ordinal).Order(StringComparer.OrdinalIgnoreCase)];
        Images = Layout == null
                     ? []
                     : [.. GetLeds(Layout).SelectMany(x => x.Images.Values.Prepend(x.Image)).Concat(Layout.Images.Values.Prepend(Layout.Image))
                                          .OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)];

        if (!Variants.Contains(_variant)) _variant = KeyboardLayoutType.Unknown;
        if ((_imageSet != null) && !ImageSets.Contains(_imageSet)) _imageSet = null;

        _view = null;
        _scene = null;
    }

    private static IEnumerable<LedLayout> GetLeds(DeviceLayout layout) => layout.Leds.Concat(layout.Variants.Values.SelectMany(x => x.Leds));

    #endregion
}
