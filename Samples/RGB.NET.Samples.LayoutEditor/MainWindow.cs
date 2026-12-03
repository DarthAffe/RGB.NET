using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using RGB.NET.Layout;

namespace RGB.NET.Samples.LayoutEditor;

/// <inheritdoc />
/// <summary>
/// Represents the editor: the file commands at the top, the device on the left, the canvas in the middle and the LEDs on the right.
/// </summary>
internal sealed class MainWindow : Window
{
    #region Constants

    private static readonly FilePickerFileType LAYOUT_FILES = new("Layout files") { Patterns = ["*.xml"] };

    #endregion

    #region Properties & Fields

    private readonly DevicePanel _device;
    private readonly LayoutCanvas _canvas;
    private readonly LedsPanel _leds;
    private readonly TextBlock _status;
    private LayoutDocument _document = LayoutDocument.CreateNew();
    private bool _isClosingConfirmed;

    #endregion

    #region Constructors

    /// <param name="path">The layout file to open, <c>null</c> to start with a new layout.</param>
    public MainWindow(string? path)
    {
        Width = 1400;
        Height = 850;

        _device = new DevicePanel();
        _canvas = new LayoutCanvas();
        _leds = new LedsPanel();
        _status = Ui.Hint();

        _canvas.SelectionChanged += led => _leds.SelectedLed = led;
        _leds.SelectionChanged += led => _canvas.SelectedLed = led;

        StackPanel commands = new() { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(8) };
        commands.Children.Add(Ui.Button("New", () => _ = NewAsync()));
        commands.Children.Add(Ui.Button("Open…", () => _ = OpenAsync()));
        commands.Children.Add(Ui.Button("Save", () => _ = SaveAsync(false)));
        commands.Children.Add(Ui.Button("Save as…", () => _ = SaveAsync(true)));

        Border status = new() { Child = _status, Padding = new Thickness(8, 4), Background = new SolidColorBrush(Color.FromRgb(24, 24, 24)) };

        Grid grid = new() { ColumnDefinitions = new ColumnDefinitions("300,*,340") };
        ScrollViewer device = new() { Content = _device, Padding = new Thickness(8, 0, 12, 8) };
        ScrollViewer leds = new() { Content = _leds, Padding = new Thickness(12, 0, 8, 8) };
        Grid.SetColumn(_canvas, 1);
        Grid.SetColumn(leds, 2);
        grid.Children.Add(device);
        grid.Children.Add(_canvas);
        grid.Children.Add(leds);

        DockPanel root = new();
        DockPanel.SetDock(commands, Dock.Top);
        DockPanel.SetDock(status, Dock.Bottom);
        root.Children.Add(commands);
        root.Children.Add(status);
        root.Children.Add(grid);
        Content = root;

        SetDocument(LayoutDocument.CreateNew());
        if (path != null)
            Load(path);
    }

    #endregion

    #region Methods

    private void SetDocument(LayoutDocument document)
    {
        _document.Changed -= OnDocumentChanged;
        _document = document;
        _document.Changed += OnDocumentChanged;

        _device.Document = document;
        _canvas.Document = document;
        _leds.Document = document;
        UpdateTitle();
    }

    private void OnDocumentChanged(object? source) => UpdateTitle();

    private void UpdateTitle()
        => Title = $"RGB.NET Layout Editor - {(_document.Path != null ? Path.GetFileName(_document.Path) : "new layout")}{(_document.IsDirty ? " *" : string.Empty)}";

    private async Task NewAsync()
    {
        if (!await ConfirmDiscardAsync()) return;

        SetDocument(LayoutDocument.CreateNew());
        _status.Text = "New layout.";
    }

    private async Task OpenAsync()
    {
        if (!await ConfirmDiscardAsync()) return;

        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open layout",
            FileTypeFilter = [LAYOUT_FILES, FilePickerFileTypes.All]
        });

        if ((files.Count == 1) && (files[0].TryGetLocalPath() is { } path))
            Load(path);
    }

    private void Load(string path)
    {
        // the error contains the file, line and position of the problem
        if (!DeviceLayoutSerializer.TryLoad(path, out DeviceLayout? layout, out LayoutError? error))
        {
            _status.Text = $"Cannot open the layout. {error}";
            return;
        }

        SetDocument(LayoutDocument.FromLayout(layout, path));
        _status.Text = $"Opened {path} with {layout.Leds.Length} LEDs.";
    }

    private async Task SaveAsync(bool choosePath)
    {
        string? path = _document.Path;
        if (choosePath || (path == null))
        {
            IStorageFile? file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save layout",
                SuggestedFileName = path != null ? Path.GetFileName(path) : $"{_document.Model ?? _document.Name ?? "Layout"}.xml",
                DefaultExtension = "xml",
                FileTypeChoices = [LAYOUT_FILES]
            });

            path = file?.TryGetLocalPath();
            if (path == null) return;
        }

        try
        {
            DeviceLayoutSerializer.Save(_document.ToLayout(), path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _status.Text = $"Cannot save the layout. {ex.Message}";
            return;
        }

        // loaded again, so the editor shows what's in the file now
        int selected = _canvas.SelectedLed != null ? _document.Leds.IndexOf(_canvas.SelectedLed) : -1;
        Load(path);
        if ((selected >= 0) && (selected < _document.Leds.Count))
            _leds.SelectedLed = _document.Leds[selected];

        _status.Text = $"Saved {path}.";
    }

    private async Task<bool> ConfirmDiscardAsync()
    {
        if (!_document.IsDirty) return true;

        return await new ConfirmDialog("The layout has unsaved changes. Discard them?", "Discard").ShowDialog<bool>(this);
    }

    /// <inheritdoc />
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_isClosingConfirmed || !_document.IsDirty) return;

        // the dialog can't be awaited here, so closing is canceled and done again once it's confirmed
        e.Cancel = true;
        _ = ConfirmCloseAsync();
    }

    private async Task ConfirmCloseAsync()
    {
        if (!await ConfirmDiscardAsync()) return;

        _isClosingConfirmed = true;
        Close();
    }

    #endregion
}
