using Avalonia.Controls;
using RGB.NET.Core;
using RGB.NET.Devices.Debug;
using RGB.NET.Layout;

namespace RGB.NET.Samples.Playground;

/// <summary>
/// Represents the controls of the simulated hardware of the debug provider: plugging devices in and out, losing the session and failing writes.
/// </summary>
internal sealed class SimulationPanel : UserControl
{
    #region Constants

    private const int FAILED_WRITES = 10;

    #endregion

    #region Properties & Fields

    private readonly EventLog _log;
    private readonly ListBox _devices;
    private readonly Button _plug;

    private DebugDeviceProvider? _provider;
    private int _nextNumber;

    private SimulatedDevice? Selected => (_devices.SelectedItem as TextBlock)?.Tag as SimulatedDevice;

    #endregion

    #region Constructors

    public SimulationPanel(EventLog log)
    {
        this._log = log;

        _devices = new ListBox { MaxHeight = 200 };
        _devices.SelectionChanged += (_, _) => UpdatePlugButton();
        _plug = Ui.Button("Unplug", TogglePlug);

        StackPanel panel = new() { Spacing = 6 };
        panel.Children.Add(Ui.Header("Simulated hardware"));
        panel.Children.Add(Ui.Hint("Check the 'simulated' provider to use it."));
        panel.Children.Add(Ui.Buttons(Ui.Button("+ Keyboard", () => Add("keyboard", SimulatedDevices.Keyboard())),
                                      Ui.Button("+ Mouse", () => Add("mouse", SimulatedDevices.Mouse())),
                                      Ui.Button("+ Strip", () => Add("strip", SimulatedDevices.Strip()))));
        panel.Children.Add(_devices);
        panel.Children.Add(Ui.Buttons(_plug, Ui.Button($"Fail {FAILED_WRITES} writes", FailWrites)));
        panel.Children.Add(Ui.Buttons(Ui.Button("Lose session", LoseSession), Ui.Button("Restore session", RestoreSession)));
        Content = panel;

        IsEnabled = false;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Uses the specified provider and plugs in a keyboard, a mouse and a strip. Called before the provider is started.
    /// </summary>
    /// <param name="provider">The provider.</param>
    public void Attach(DebugDeviceProvider provider)
    {
        _provider = provider;
        _devices.Items.Clear();
        _nextNumber = 0;
        IsEnabled = true;

        Add("keyboard", SimulatedDevices.Keyboard());
        Add("mouse", SimulatedDevices.Mouse());
        Add("strip", SimulatedDevices.Strip());
    }

    /// <summary>
    /// Stops using the specified provider.
    /// </summary>
    /// <param name="provider">The provider.</param>
    public void Detach(DebugDeviceProvider provider)
    {
        if (provider != _provider) return;

        _provider = null;
        _devices.Items.Clear();
        IsEnabled = false;
    }

    private void Add(string name, DeviceLayout layout)
    {
        if (_provider == null) return;

        SimulatedDevice device = new($"{name}-{++_nextNumber}", layout);
        device.Id = _provider.SimulateArrive(layout, device.Key);
        device.IsPresent = true;

        _devices.Items.Add(device.View);
        _devices.SelectedItem = device.View;
        _log.Add($"Simulation: {device.Key} plugged in");
    }

    private void TogglePlug()
    {
        if ((_provider == null) || (Selected is not { } device)) return;

        if (device.IsPresent)
            _provider.SimulateDepart(device.Id);
        else
            _provider.SimulateArrive(device.Layout, device.Key);

        device.IsPresent = !device.IsPresent;
        _log.Add($"Simulation: {device.Key} {(device.IsPresent ? "plugged in" : "unplugged")}");
        UpdatePlugButton();
    }

    private void FailWrites()
    {
        if ((_provider == null) || (Selected is not { } device)) return;

        _provider.FailNextWrites(device.Id, FAILED_WRITES);
        _log.Add($"Simulation: the next {FAILED_WRITES} writes to {device.Key} fail");
    }

    private void LoseSession()
    {
        if (_provider == null) return;

        _provider.SimulateSessionLost();
        _log.Add("Simulation: session lost");
    }

    private void RestoreSession()
    {
        if (_provider == null) return;

        _provider.SimulateSessionRestored();
        _log.Add("Simulation: session available again, the provider reconnects with its next retry");
    }

    private void UpdatePlugButton() => _plug.Content = Selected is { IsPresent: false } ? "Plug in" : "Unplug";

    #endregion

    /// <summary>
    /// Represents a simulated device, plugged in or not.
    /// </summary>
    private sealed class SimulatedDevice
    {
        #region Properties & Fields

        public string Key { get; }
        public DeviceLayout Layout { get; }
        public TextBlock View { get; }
        public DeviceId Id { get; set; }

        public bool IsPresent
        {
            get;
            set
            {
                field = value;
                View.Text = $"{Key}  ({(value ? "plugged in" : "unplugged")})";
            }
        }

        #endregion

        #region Constructors

        public SimulatedDevice(string key, DeviceLayout layout)
        {
            this.Key = key;
            this.Layout = layout;
            this.View = new TextBlock { Tag = this };
        }

        #endregion
    }
}
