using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Media;
using RGB.NET.Core;

namespace RGB.NET.Samples.LayoutEditor;

/// <summary>
/// Represents the list of the LEDs in the order they are saved and the properties of the selected one.
/// </summary>
internal sealed class LedsPanel : UserControl
{
    #region Properties & Fields

    private readonly ListBox _list;

    private readonly StackPanel _properties;
    private readonly AutoCompleteBox _id;

    private readonly NumericUpDown _x;
    private readonly NumericUpDown _y;
    private readonly NumericUpDown _width;
    private readonly NumericUpDown _height;

    private readonly ComboBox _shape;
    private readonly TextBox _shapeData;
    private readonly Control _shapeDataRow;

    private readonly TextBlock _problem;
    private readonly TextBlock _details;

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

            RefreshList();
            RefreshProperties();
        }
    }

    public EditableLed? SelectedLed
    {
        get => (_list.SelectedItem as TextBlock)?.Tag as EditableLed;
        set => _list.SelectedItem = _list.Items.OfType<TextBlock>().FirstOrDefault(item => item.Tag == value);
    }

    #endregion

    #region Events

    public event Action<EditableLed?>? SelectionChanged;

    #endregion

    #region Constructors

    public LedsPanel()
    {
        _list = new ListBox { Height = 260 };
        _list.SelectionChanged += (_, _) =>
        {
            if (_isRefreshing) return;

            RefreshProperties();
            SelectionChanged?.Invoke(SelectedLed);
        };

        _id = new AutoCompleteBox
        {
            ItemsSource = LedIds.Names,
            FilterMode = AutoCompleteFilterMode.ContainsOrdinal,
            MinimumPrefixLength = 2,
            MaxDropDownHeight = 300
        };
        // TextChanged is raised after the refresh as well, only real changes count
        _id.TextChanged += (_, _) => EditText(_id.Text?.Trim() ?? string.Empty, led => led.Id, (led, text) => led.Id = text);

        _x = Millimeters(-10000, (led, value) => led.X = value);
        _y = Millimeters(-10000, (led, value) => led.Y = value);
        _width = Millimeters(0, (led, value) => led.Width = value);
        _height = Millimeters(0, (led, value) => led.Height = value);

        _shape = new ComboBox { ItemsSource = Enum.GetValues<Shape>() };
        _shape.SelectionChanged += (_, _) => Edit(led => led.Shape = _shape.SelectedItem as Shape? ?? Shape.Rectangle);
        _shapeData = new TextBox { PlaceholderText = "M 0,0 L 1,0 L 1,1 L 0,1 Z", TextWrapping = TextWrapping.Wrap };
        _shapeData.TextChanged += (_, _) => EditText(_shapeData.Text ?? string.Empty, led => led.ShapeData ?? string.Empty, (led, text) => led.ShapeData = text);
        _shapeDataRow = Ui.Labeled("Path (0..1)", _shapeData);

        _problem = new TextBlock { Foreground = Brushes.OrangeRed, TextWrapping = TextWrapping.Wrap };
        _details = Ui.Hint();

        _properties = new StackPanel { Spacing = 4 };
        _properties.Children.Add(Ui.Labeled("Id", _id));
        _properties.Children.Add(Ui.Labeled("X (mm)", _x));
        _properties.Children.Add(Ui.Labeled("Y (mm)", _y));
        _properties.Children.Add(Ui.Labeled("Width (mm)", _width));
        _properties.Children.Add(Ui.Labeled("Height (mm)", _height));
        _properties.Children.Add(Ui.Labeled("Shape", _shape));
        _properties.Children.Add(_shapeDataRow);
        _properties.Children.Add(_problem);
        _properties.Children.Add(_details);

        StackPanel panel = new() { Spacing = 6 };
        panel.Children.Add(Ui.Header("LEDs"));
        panel.Children.Add(Ui.Hint("Drag LEDs on the canvas, Shift for 0.01 mm steps. The arrow keys move the selected one."));
        panel.Children.Add(Ui.Buttons(Ui.Button("Add", Add),
                                      Ui.Button("Remove", Remove),
                                      Ui.Button("Up", () => Move(-1)),
                                      Ui.Button("Down", () => Move(1))));
        panel.Children.Add(_list);
        panel.Children.Add(_properties);
        Content = panel;

        RefreshProperties();
    }

    #endregion

    #region Methods

    private NumericUpDown Millimeters(double minimum, Action<EditableLed, float> set)
    {
        NumericUpDown number = Ui.Number(minimum, 10000, 0.5, "0.##");
        number.ValueChanged += (_, _) => Edit(led => set(led, (float)(number.Value ?? 0)));
        return number;
    }

    private void OnDocumentChanged(object? source)
    {
        RefreshList();
        if (source != this)
            RefreshProperties();
        else
            RefreshProblem();
    }

    private void RefreshList()
    {
        EditableLed? selected = SelectedLed;
        Dictionary<EditableLed, string> problems = _document.GetProblems();

        _isRefreshing = true;
        try
        {
            // Rebuilt only if LEDs were added, removed or moved, otherwise the texts are updated
            List<TextBlock> items = [.. _list.Items.OfType<TextBlock>()];
            if (!items.Select(item => item.Tag).SequenceEqual(_document.Leds))
            {
                items = [.. _document.Leds.Select(led => new TextBlock { Tag = led })];
                _list.Items.Clear();
                foreach (TextBlock item in items)
                    _list.Items.Add(item);
            }

            for (int i = 0; i < items.Count; i++)
            {
                EditableLed led = (EditableLed)items[i].Tag!;
                bool hasProblem = problems.ContainsKey(led);
                items[i].Text = $"{i + 1,3}  {(led.Id.Length > 0 ? led.Id : "(no id)")}";
                if (hasProblem)
                    items[i].Foreground = Brushes.OrangeRed;
                else
                    items[i].ClearValue(TextBlock.ForegroundProperty);
            }

            SelectedLed = selected;
        }
        finally
        {
            _isRefreshing = false;
        }
    }

    private void RefreshProperties()
    {
        EditableLed? led = SelectedLed;
        _properties.IsVisible = led != null;
        if (led == null) return;

        _isRefreshing = true;
        try
        {
            _id.Text = led.Id;
            _x.Value = (decimal)led.X;
            _y.Value = (decimal)led.Y;
            _width.Value = (decimal)led.Width;
            _height.Value = (decimal)led.Height;
            _shape.SelectedItem = led.Shape;
            _shapeData.Text = led.ShapeData;
            _shapeDataRow.IsVisible = led.Shape == Shape.Custom;

            List<string> details = [];
            if ((led.DescriptiveX ?? led.DescriptiveY ?? led.DescriptiveWidth ?? led.DescriptiveHeight) != null)
                details.Add($"In the file as X '{led.DescriptiveX}', Y '{led.DescriptiveY}', width '{led.DescriptiveWidth}', height '{led.DescriptiveHeight}'. "
                          + "Saving keeps these as long as they still give the same values.");
            if (led.CustomData != null)
                details.Add($"Custom data ({string.Join(", ", led.CustomData.Elements().Select(element => element.Name.LocalName))}) is kept as it is.");
            _details.Text = string.Join(Environment.NewLine, details);
        }
        finally
        {
            _isRefreshing = false;
        }

        RefreshProblem();
    }

    private void RefreshProblem()
    {
        EditableLed? led = SelectedLed;
        string? problem = led == null ? null : _document.GetProblems().GetValueOrDefault(led);
        _problem.Text = problem;
        _problem.IsVisible = problem != null;
    }

    private void Edit(Action<EditableLed> edit)
    {
        if (_isRefreshing || (SelectedLed is not { } led)) return;

        edit(led);
        _shapeDataRow.IsVisible = led.Shape == Shape.Custom;
        _document.NotifyChanged(this);
    }

    private void EditText(string text, Func<EditableLed, string> get, Action<EditableLed, string> set)
    {
        if ((SelectedLed is { } led) && (text != get(led)))
            Edit(selected => set(selected, text));
    }

    private void Add()
    {
        EditableLed led = _document.AddLed(SelectedLed);
        _document.NotifyChanged(null);
        Select(led);
    }

    private void Remove()
    {
        if (SelectedLed is not { } led) return;

        int index = _document.Leds.IndexOf(led);
        _document.Leds.RemoveAt(index);
        _document.NotifyChanged(null);
        Select(_document.Leds.Count == 0 ? null : _document.Leds[Math.Min(index, _document.Leds.Count - 1)]);
    }

    private void Move(int offset)
    {
        if (SelectedLed is not { } led) return;

        _document.Move(led, offset);
        _document.NotifyChanged(null);
    }

    private void Select(EditableLed? led)
    {
        SelectedLed = led;
        _list.ScrollIntoView(_list.SelectedIndex);
    }

    #endregion
}
