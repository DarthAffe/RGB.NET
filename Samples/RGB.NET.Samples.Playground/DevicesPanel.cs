using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Threading;
using RGB.NET.Core;

namespace RGB.NET.Samples.Playground;

/// <summary>
/// Represents the list of the devices on the surface and the properties of the selected one.
/// </summary>
internal sealed class DevicesPanel : UserControl
{
    #region Properties & Fields

    private readonly RGBSurface _surface;
    private readonly Dictionary<IRGBDevice, TextBlock> _items = [];
    private readonly ListBox _list;

    private readonly StackPanel _properties;
    private readonly TextBlock _details;

    private readonly NumericUpDown _x;
    private readonly NumericUpDown _y;
    private readonly NumericUpDown _rotation;
    private readonly NumericUpDown _scale;
    private readonly NumericUpDown _minUpdateInterval;

    private readonly Slider _red;
    private readonly Slider _green;
    private readonly Slider _blue;

    private readonly Button _remove;

    private bool _isRefreshing;

    /// <summary>
    /// Gets or sets the selected device.
    /// </summary>
    public IRGBDevice? SelectedDevice
    {
        get => (_list.SelectedItem as TextBlock)?.Tag as IRGBDevice;
        set => _list.SelectedItem = (value != null) && _items.TryGetValue(value, out TextBlock? item) ? item : null;
    }

    #endregion

    #region Events

    /// <summary>
    /// Occurs when the selected device changed.
    /// </summary>
    public event Action<IRGBDevice?>? SelectionChanged;

    #endregion

    #region Constructors

    /// <param name="surface">The surface. Its structural events have to arrive on the UI thread.</param>
    public DevicesPanel(RGBSurface surface)
    {
        this._surface = surface;

        _list = new ListBox { MaxHeight = 260 };
        _list.SelectionChanged += (_, _) =>
        {
            RefreshProperties();
            SelectionChanged?.Invoke(SelectedDevice);
        };

        _details = Ui.Hint();
        _x = Ui.Number(-10000, 10000, 5, "0.#");
        _y = Ui.Number(-10000, 10000, 5, "0.#");
        _rotation = Ui.Number(-360, 360, 15, "0.#");
        _scale = Ui.Number(0.1, 10, 0.1, "0.0#");
        _minUpdateInterval = Ui.Number(0, 5000, 10, "0");
        _red = Ui.Slider(0, 1, 1);
        _green = Ui.Slider(0, 1, 1);
        _blue = Ui.Slider(0, 1, 1);
        _remove = Ui.Button("Remove", Remove);

        _x.ValueChanged += (_, _) => Edit(device => device.Location = new Point((float)(_x.Value ?? 0), device.Location.Y));
        _y.ValueChanged += (_, _) => Edit(device => device.Location = new Point(device.Location.X, (float)(_y.Value ?? 0)));
        _rotation.ValueChanged += (_, _) => Edit(device => device.Rotation = new Rotation((float)(_rotation.Value ?? 0)));
        _scale.ValueChanged += (_, _) => Edit(device => device.Scale = new Scale((float)(_scale.Value ?? 1)));
        _minUpdateInterval.ValueChanged += (_, _) => Edit(device => device.MinUpdateInterval = _minUpdateInterval.Value is decimal ms and > 0 ? TimeSpan.FromMilliseconds((double)ms) : null);
        _red.ValueChanged += (_, _) => Edit(SetGain);
        _green.ValueChanged += (_, _) => Edit(SetGain);
        _blue.ValueChanged += (_, _) => Edit(SetGain);

        _properties = new StackPanel { Spacing = 4, IsVisible = false };
        _properties.Children.Add(_details);
        _properties.Children.Add(Ui.Labeled("X", _x));
        _properties.Children.Add(Ui.Labeled("Y", _y));
        _properties.Children.Add(Ui.Labeled("Rotation (°)", _rotation));
        _properties.Children.Add(Ui.Labeled("Scale", _scale));
        _properties.Children.Add(Ui.Labeled("Min. interval (ms)", _minUpdateInterval));
        _properties.Children.Add(Ui.Hint("Color correction (gain per channel)"));
        _properties.Children.Add(Ui.Labeled("Red", _red));
        _properties.Children.Add(Ui.Labeled("Green", _green));
        _properties.Children.Add(Ui.Labeled("Blue", _blue));
        _properties.Children.Add(Ui.Buttons(_remove));

        StackPanel panel = new() { Spacing = 6 };
        panel.Children.Add(Ui.Header("Devices"));
        panel.Children.Add(Ui.Hint("Drag devices in the preview to move them."));
        panel.Children.Add(Ui.Buttons(Ui.Button("Arrange", () => surface.AlignDevices())));
        panel.Children.Add(_list);
        panel.Children.Add(_properties);
        Content = panel;

        surface.DevicesChanged += OnDevicesChanged;
        surface.LayoutChanged += (_, _) => RefreshProperties();
    }

    #endregion

    #region Methods

    private void OnDevicesChanged(object? sender, DevicesChangedEventArgs e)
    {
        foreach (IRGBDevice device in e.Removed)
            if (_items.Remove(device, out TextBlock? item))
            {
                device.ConnectionChanged -= OnConnectionChanged;
                _list.Items.Remove(item);
            }

        foreach (IRGBDevice device in e.Added)
        {
            TextBlock item = new() { Tag = device };
            if (!_items.TryAdd(device, item)) continue;

            _list.Items.Add(item);
            device.ConnectionChanged += OnConnectionChanged;
            UpdateItem(device);
        }
    }

    // Raised on a thread of the provider
    private void OnConnectionChanged(object? sender, DeviceConnectionChangedEventArgs e)
        => Dispatcher.UIThread.Post(() =>
        {
            UpdateItem(e.Device);
            if (e.Device == SelectedDevice)
                RefreshProperties();
        });

    private void UpdateItem(IRGBDevice device)
    {
        if (_items.TryGetValue(device, out TextBlock? item))
            item.Text = $"{device.DeviceInfo.DeviceName}{Environment.NewLine}    {device.Provider.Name} · {device.DeviceInfo.DeviceType} · {device.ConnectionState}";
    }

    private void RefreshProperties()
    {
        IRGBDevice? device = SelectedDevice;
        _properties.IsVisible = device != null;
        if (device == null) return;

        _isRefreshing = true;
        try
        {
            _details.Text = $"{device.Id}{Environment.NewLine}{device.Leds.Count} LEDs, {device.ConnectionState}";
            _x.Value = (decimal)device.Location.X;
            _y.Value = (decimal)device.Location.Y;
            _rotation.Value = (decimal)device.Rotation.Degrees;
            _scale.Value = (decimal)device.Scale.Horizontal;
            _minUpdateInterval.Value = (decimal)(device.MinUpdateInterval?.TotalMilliseconds ?? 0);

            RgbGainCorrection gain = device.ColorCorrections.OfType<RgbGainCorrection>().FirstOrDefault() ?? new RgbGainCorrection(1, 1, 1);
            _red.Value = gain.Red;
            _green.Value = gain.Green;
            _blue.Value = gain.Blue;

            _remove.IsEnabled = device.ConnectionState == DeviceConnectionState.Disconnected;
        }
        finally
        {
            _isRefreshing = false;
        }
    }

    private void Edit(Action<IRGBDevice> edit)
    {
        if (_isRefreshing || (SelectedDevice is not { } device)) return;

        edit(device);
    }

    private void SetGain(IRGBDevice device)
    {
        foreach (RgbGainCorrection correction in device.ColorCorrections.OfType<RgbGainCorrection>().ToArray())
            device.ColorCorrections.Remove(correction);

        device.ColorCorrections.Add(new RgbGainCorrection((float)_red.Value, (float)_green.Value, (float)_blue.Value));
    }

    // Only a disconnected device can be removed, a connected one is part of the hardware
    private void Remove()
    {
        if (SelectedDevice is { } device)
            device.Provider.Remove(device);
    }

    #endregion
}
