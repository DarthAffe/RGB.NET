using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using RGB.NET.Core;
using RGB.NET.Devices.Debug;

namespace RGB.NET.Samples.Playground;

/// <inheritdoc />
/// <summary>
/// Represents the playground: the providers and simulated hardware on the left, the preview in the middle,
/// the devices and the effect on the right and the events at the bottom.
/// </summary>
internal sealed class MainWindow : Window
{
    #region Constants

    private const string SIMULATED = "simulated";

    #endregion

    #region Properties & Fields

    private readonly EventLog _log;
    private readonly ProvidersPanel _providers;

    #endregion

    #region Constructors

    /// <param name="surface">The surface to show. Its structural events have to arrive on the UI thread.</param>
    public MainWindow(RGBSurface surface)
    {
        _log = new EventLog();

        SimulationPanel simulation = new(_log);
        IEnumerable<KeyValuePair<string, Func<IRGBDeviceProvider>>> providers =
            [new(SIMULATED, () => new DebugDeviceProvider(new DebugProviderOptions { RecordWrites = false })),
             .. KnownProviders.Create().OrderBy(provider => provider.Key, StringComparer.Ordinal)];
        _providers = new ProvidersPanel(surface, _log, providers);
        _providers.ProviderCreated += provider =>
        {
            if (provider is DebugDeviceProvider debug)
                simulation.Attach(debug);
        };
        _providers.ProviderRemoved += provider =>
        {
            if (provider is DebugDeviceProvider debug)
                simulation.Detach(debug);
        };

        SurfacePreview preview = new(surface);
        DevicesPanel devices = new(surface);
        preview.SelectionChanged += device => devices.SelectedDevice = device;
        devices.SelectionChanged += device => preview.SelectedDevice = device;

        surface.DevicesChanged += OnDevicesChanged;
        surface.LayoutChanged += (_, e) => _log.Add($"Surface: layout changed (version {e.LayoutVersion})", "layout");

        Grid grid = new()
        {
            ColumnDefinitions = new ColumnDefinitions("300,*,340"),
            RowDefinitions = new RowDefinitions("*,4,180")
        };
        Add(grid, Scrollable(_providers, simulation), 0, 0);
        Add(grid, preview, 0, 1);
        Add(grid, Scrollable(devices, new EffectPanel(surface)), 0, 2);
        Add(grid, new GridSplitter { ResizeDirection = GridResizeDirection.Rows }, 1, 0, 3);
        Add(grid, _log, 2, 0, 3);

        Title = "RGB.NET Playground";
        Width = 1400;
        Height = 860;
        Content = grid;

        Opened += (_, _) => _providers.Enable(SIMULATED);
    }

    #endregion

    #region Methods

    private void OnDevicesChanged(object? sender, DevicesChangedEventArgs e)
    {
        foreach (IRGBDevice device in e.Removed)
        {
            device.ConnectionChanged -= OnConnectionChanged;
            _log.Add($"Surface: removed {device.DeviceInfo.DeviceName}");
        }

        foreach (IRGBDevice device in e.Added)
        {
            device.ConnectionChanged += OnConnectionChanged;
            _log.Add($"Surface: added {device.DeviceInfo.DeviceName} ({device.Provider.Name}, {device.Leds.Count} LEDs)");
        }
    }

    // raised on a thread of the provider
    private void OnConnectionChanged(object? sender, DeviceConnectionChangedEventArgs e)
        => _log.Add($"{e.Device.DeviceInfo.DeviceName}: {e.OldState} -> {e.NewState} ({e.Reason}){(e.Exception != null ? $" {e.Exception.Message}" : "")}");

    private static ScrollViewer Scrollable(params Control[] panels)
    {
        StackPanel stack = new() { Margin = new Thickness(12, 0, 12, 12) };
        stack.Children.AddRange(panels);
        return new ScrollViewer { Content = stack, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
    }

    private static void Add(Grid grid, Control control, int row, int column, int columnSpan = 1)
    {
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        Grid.SetColumnSpan(control, columnSpan);
        grid.Children.Add(control);
    }

    #endregion
}
