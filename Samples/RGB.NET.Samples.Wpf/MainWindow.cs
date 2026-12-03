using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using RGB.NET.Core;
using RGB.NET.Rendering;
using Color = RGB.NET.Core.Color;
using RgbSolidColorBrush = RGB.NET.Rendering.SolidColorBrush;
using WpfColor = System.Windows.Media.Color;
using WpfSolidColorBrush = System.Windows.Media.SolidColorBrush;

namespace RGB.NET.Samples.Wpf;

/// <summary>
/// Lists the providers and devices and colors all LEDs with the hue of a slider.
/// </summary>
internal sealed class MainWindow : Window
{
    #region Properties & Fields

    private readonly RGBSurface _surface;
    private readonly ImmutableArray<IRGBDeviceProvider> _providers;
    private readonly RgbSolidColorBrush _brush = new(Color.FromHsv(0, 1, 1));
    private readonly SurfaceLedGroup _group;

    private readonly ObservableCollection<ProviderRow> _providerRows = [];
    private readonly ObservableCollection<DeviceRow> _deviceRows = [];
    private readonly Border _swatch = new() { Width = 24, Height = 24, Margin = new Thickness(8, 0, 0, 0) };
    private readonly TextBlock _status = new() { Margin = new Thickness(8) };

    /// <summary>
    /// Gets or sets the text of the status bar.
    /// </summary>
    public string Status
    {
        get => _status.Text;
        set => _status.Text = value;
    }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="MainWindow"/> class.
    /// </summary>
    /// <param name="surface">The surface from the container.</param>
    /// <param name="providers">The providers from the container. They are not started yet.</param>
    public MainWindow(RGBSurface surface, IEnumerable<IRGBDeviceProvider> providers)
    {
        this._surface = surface;
        this._providers = [.. providers];

        Title = "RGB.NET - WPF";
        Width = 900;
        Height = 560;

        Slider hue = new() { Minimum = 0, Maximum = 360, Width = 360, VerticalAlignment = VerticalAlignment.Center };
        hue.ValueChanged += (_, e) => SetHue((float)e.NewValue);

        StackPanel toolbar = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(8) };
        toolbar.Children.Add(new TextBlock { Text = "Hue", Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
        toolbar.Children.Add(hue);
        toolbar.Children.Add(_swatch);

        ListView providerList = new() { ItemsSource = _providerRows, Width = 280, Margin = new Thickness(8, 0, 4, 0) };
        providerList.View = new GridView { Columns = { Column("Provider", nameof(ProviderRow.Name), 140), Column("State", nameof(ProviderRow.State), 110) } };

        ListView deviceList = new() { ItemsSource = _deviceRows, Margin = new Thickness(4, 0, 8, 0) };
        deviceList.View = new GridView
        {
            Columns =
            {
                Column("Device", nameof(DeviceRow.Name), 250),
                Column("Type", nameof(DeviceRow.Type), 100),
                Column("LEDs", nameof(DeviceRow.LedCount), 50),
                Column("Connection", nameof(DeviceRow.Connection), 100)
            }
        };

        DockPanel root = new();
        DockPanel.SetDock(toolbar, Dock.Top);
        DockPanel.SetDock(_status, Dock.Bottom);
        DockPanel.SetDock(providerList, Dock.Left);
        root.Children.Add(toolbar);
        root.Children.Add(_status);
        root.Children.Add(providerList);
        root.Children.Add(deviceList);
        Content = root;

        foreach (IRGBDeviceProvider provider in _providers)
        {
            _providerRows.Add(new ProviderRow(provider, provider.State));
            provider.StateChanged += OnProviderStateChanged;
        }

        // the surface raises it on the UI thread, since its EventContext is the one of the dispatcher
        _surface.DevicesChanged += OnDevicesChanged;

        _group = new SurfaceLedGroup(_surface) { Brush = _brush };
        SetHue(0);

        Closed += OnClosed;
    }

    #endregion

    #region Methods

    private void SetHue(float hue)
    {
        Color color = Color.FromHsv(hue, 1, 1);
        _brush.Color = color;
        _swatch.Background = new WpfSolidColorBrush(WpfColor.FromRgb(color.R8, color.G8, color.B8));
    }

    private void OnDevicesChanged(object? sender, DevicesChangedEventArgs e)
    {
        foreach (IRGBDevice device in e.Removed)
        {
            device.ConnectionChanged -= OnConnectionChanged;

            DeviceRow? row = _deviceRows.FirstOrDefault(x => x.Device == device);
            if (row != null)
                _deviceRows.Remove(row);
        }

        foreach (IRGBDevice device in e.Added)
        {
            _deviceRows.Add(new DeviceRow(device, device.ConnectionState));
            device.ConnectionChanged += OnConnectionChanged;
        }
    }

    // raised on the thread of the provider, so it's handed to the UI thread
    private void OnConnectionChanged(object? sender, DeviceConnectionChangedEventArgs e)
        => Dispatcher.BeginInvoke(() =>
        {
            for (int i = 0; i < _deviceRows.Count; i++)
                if (_deviceRows[i].Device == e.Device)
                    _deviceRows[i] = new DeviceRow(e.Device, e.NewState);
        });

    // raised on the thread of the provider, so it's handed to the UI thread
    private void OnProviderStateChanged(object? sender, ProviderStateChangedEventArgs e)
        => Dispatcher.BeginInvoke(() =>
        {
            for (int i = 0; i < _providerRows.Count; i++)
                if (_providerRows[i].Provider == sender)
                    _providerRows[i] = new ProviderRow(_providerRows[i].Provider, e.NewState);
        });

    private void OnClosed(object? sender, EventArgs e)
    {
        foreach (IRGBDeviceProvider provider in _providers)
            provider.StateChanged -= OnProviderStateChanged;

        _surface.DevicesChanged -= OnDevicesChanged;
        _group.Detach();
    }

    private static GridViewColumn Column(string header, string path, double width) => new() { Header = header, DisplayMemberBinding = new Binding(path), Width = width };

    #endregion

    #region Types

    private sealed record ProviderRow(IRGBDeviceProvider Provider, ProviderState State)
    {
        public string Name => Provider.Name;
    }

    private sealed record DeviceRow(IRGBDevice Device, DeviceConnectionState Connection)
    {
        public string Name => Device.DeviceInfo.DeviceName;
        public RGBDeviceType Type => Device.DeviceInfo.DeviceType;
        public int LedCount => Device.Leds.Count;
    }

    #endregion
}
