using System;
using System.Linq;
using System.Xml.Linq;
using Avalonia.Controls;
using RGB.NET.Core;

namespace RGB.NET.Samples.LayoutEditor;

/// <summary>
/// Represents the properties of the device the layout describes.
/// </summary>
internal sealed class DevicePanel : UserControl
{
    #region Constants

    private static readonly RGBDeviceType[] TYPES = [.. Enum.GetValues<RGBDeviceType>().Where(type => type != RGBDeviceType.All)];

    #endregion

    #region Properties & Fields

    private readonly TextBox _name;
    private readonly TextBox _description;
    private readonly TextBox _author;
    private readonly TextBox _vendor;
    private readonly TextBox _model;

    private readonly ComboBox _type;
    private readonly ComboBox _shape;

    private readonly NumericUpDown _width;
    private readonly NumericUpDown _height;
    private readonly NumericUpDown _ledUnitWidth;
    private readonly NumericUpDown _ledUnitHeight;

    private readonly TextBlock _customData;

    private bool _isRefreshing;

    private LayoutDocument _document = LayoutDocument.CreateNew();
    public LayoutDocument Document
    {
        get => _document;
        set
        {
            _document.Changed -= OnDocumentChanged;
            _document = value;
            _document.Changed += OnDocumentChanged;

            Refresh();
        }
    }

    #endregion

    #region Constructors

    public DevicePanel()
    {
        _name = Text(() => _document.Name, text => _document.Name = text);
        _description = Text(() => _document.Description, text => _document.Description = text);
        _description.AcceptsReturn = true;
        _description.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        _author = Text(() => _document.Author, text => _document.Author = text);
        _vendor = Text(() => _document.Vendor, text => _document.Vendor = text);
        _model = Text(() => _document.Model, text => _document.Model = text);

        _type = new ComboBox { ItemsSource = TYPES };
        _type.SelectionChanged += (_, _) => Edit(() => _document.Type = _type.SelectedItem as RGBDeviceType? ?? RGBDeviceType.Unknown);
        _shape = new ComboBox { ItemsSource = Enum.GetValues<Shape>() };
        _shape.SelectionChanged += (_, _) => Edit(() => _document.Shape = _shape.SelectedItem as Shape? ?? Shape.Rectangle);

        _width = Millimeters(value => _document.Width = value);
        _height = Millimeters(value => _document.Height = value);
        _ledUnitWidth = Millimeters(value => _document.LedUnitWidth = value);
        _ledUnitHeight = Millimeters(value => _document.LedUnitHeight = value);

        _customData = Ui.Hint();

        StackPanel panel = new() { Spacing = 4 };
        panel.Children.Add(Ui.Header("Device"));
        panel.Children.Add(Ui.Labeled("Name", _name));
        panel.Children.Add(Ui.Labeled("Description", _description));
        panel.Children.Add(Ui.Labeled("Author", _author));
        panel.Children.Add(Ui.Labeled("Vendor", _vendor));
        panel.Children.Add(Ui.Labeled("Model", _model));
        panel.Children.Add(Ui.Labeled("Type", _type));
        panel.Children.Add(Ui.Labeled("Shape", _shape));
        panel.Children.Add(Ui.Header("Size (mm)"));
        panel.Children.Add(Ui.Labeled("Width", _width));
        panel.Children.Add(Ui.Labeled("Height", _height));
        panel.Children.Add(Ui.Buttons(Ui.Button("Fit to LEDs", FitToLeds)));
        panel.Children.Add(Ui.Header("LED unit (mm)"));
        panel.Children.Add(Ui.Hint("LED sizes without \"mm\" in the file are multiples of this unit."));
        panel.Children.Add(Ui.Labeled("Width", _ledUnitWidth));
        panel.Children.Add(Ui.Labeled("Height", _ledUnitHeight));
        panel.Children.Add(_customData);
        Content = panel;
    }

    #endregion

    #region Methods

    private TextBox Text(Func<string?> get, Action<string?> set)
    {
        TextBox text = new();
        text.TextChanged += (_, _) =>
        {
            // TextChanged is raised after the refresh as well, only real changes count
            string? value = string.IsNullOrEmpty(text.Text) ? null : text.Text;
            if (value != get())
                Edit(() => set(value));
        };
        return text;
    }

    private NumericUpDown Millimeters(Action<float> set)
    {
        NumericUpDown number = Ui.Number(0, 10000, 1, "0.##");
        number.ValueChanged += (_, _) => Edit(() => set((float)(number.Value ?? 0)));
        return number;
    }

    private void OnDocumentChanged(object? source)
    {
        if (source != this)
            Refresh();
    }

    private void Refresh()
    {
        _isRefreshing = true;
        try
        {
            _name.Text = _document.Name;
            _description.Text = _document.Description;
            _author.Text = _document.Author;
            _vendor.Text = _document.Vendor;
            _model.Text = _document.Model;

            // Combined types are not in the list, but are kept
            _type.ItemsSource = TYPES.Contains(_document.Type) ? TYPES : [.. TYPES, _document.Type];
            _type.SelectedItem = _document.Type;
            _shape.SelectedItem = _document.Shape;

            _width.Value = (decimal)_document.Width;
            _height.Value = (decimal)_document.Height;
            _ledUnitWidth.Value = (decimal)_document.LedUnitWidth;
            _ledUnitHeight.Value = (decimal)_document.LedUnitHeight;

            _customData.Text = _document.CustomData is not XElement customData
                                   ? string.Empty
                                   : $"Custom data ({string.Join(", ", customData.Elements().Select(element => element.Name.LocalName))}) is kept as it is.";
        }
        finally
        {
            _isRefreshing = false;
        }
    }

    private void FitToLeds()
    {
        _document.FitSizeToLeds();
        _document.NotifyChanged(null);
    }

    private void Edit(Action edit)
    {
        if (_isRefreshing) return;

        edit();
        _document.NotifyChanged(this);
    }

    #endregion
}
