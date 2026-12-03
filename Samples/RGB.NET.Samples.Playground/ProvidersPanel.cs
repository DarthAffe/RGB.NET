using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using RGB.NET.Core;
using Point = RGB.NET.Core.Point;

namespace RGB.NET.Samples.Playground;

/// <summary>
/// Represents the list of providers. Each one can be added to and removed from the surface.
/// </summary>
internal sealed class ProvidersPanel : UserControl
{
    #region Constants

    private const float DEVICE_SPACING = 10;

    #endregion

    #region Properties & Fields

    private readonly RGBSurface _surface;
    private readonly EventLog _log;
    private readonly Dictionary<string, ProviderRow> _rows = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _placementLock = new();
    private float _nextX;

    #endregion

    #region Events

    /// <summary>
    /// Occurs when a provider was created, right before it is added to the surface.
    /// </summary>
    public event Action<IRGBDeviceProvider>? ProviderCreated;

    /// <summary>
    /// Occurs when a provider was removed from the surface and disposed.
    /// </summary>
    public event Action<IRGBDeviceProvider>? ProviderRemoved;

    #endregion

    #region Constructors

    public ProvidersPanel(RGBSurface surface, EventLog log, IEnumerable<KeyValuePair<string, Func<IRGBDeviceProvider>>> providers)
    {
        this._surface = surface;
        this._log = log;

        StackPanel panel = new() { Spacing = 6 };
        panel.Children.Add(Ui.Header("Providers"));
        panel.Children.Add(Ui.Hint("Each provider is created when it is checked and disposed when it is unchecked."));
        foreach ((string name, Func<IRGBDeviceProvider> factory) in providers)
        {
            ProviderRow row = new(this, name, factory);
            _rows.Add(name, row);
            panel.Children.Add(row);
        }

        Content = panel;

        surface.DevicesChanged += OnDevicesChanged;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Checks the provider with the specified name, which adds it to the surface.
    /// </summary>
    /// <param name="name">The name of the provider.</param>
    public void Enable(string name)
    {
        if (_rows.TryGetValue(name, out ProviderRow? row))
            row.Enable();
    }

    // new devices are placed right of the others, devices placed before keep their location
    // _nextX covers devices of the same enumeration, which become visible on the surface together
    private void PlaceDevice(IRGBDevice device)
    {
        lock (_placementLock)
        {
            Rectangle boundary = _surface.Boundary;
            float right = _surface.Devices.IsEmpty ? 0 : boundary.Location.X + boundary.Size.Width + DEVICE_SPACING;
            float x = Math.Max(_nextX, right);
            device.Location = new Point(x, 0);
            _nextX = x + device.Boundary.Size.Width + DEVICE_SPACING;
        }
    }

    private void OnDevicesChanged(object? sender, DevicesChangedEventArgs e)
    {
        lock (_placementLock)
            if (_surface.Devices.IsEmpty)
                _nextX = 0;
    }

    #endregion

    /// <summary>
    /// Represents one provider with its checkbox, state and problems.
    /// </summary>
    private sealed class ProviderRow : StackPanel
    {
        #region Properties & Fields

        private readonly ProvidersPanel _owner;
        private readonly string _name;
        private readonly Func<IRGBDeviceProvider> _factory;
        private readonly CheckBox _toggle;
        private readonly TextBlock _state;
        private readonly TextBlock _problems;
        private IRGBDeviceProvider? _provider;
        private bool _isReverting;

        #endregion

        #region Constructors

        public ProviderRow(ProvidersPanel owner, string name, Func<IRGBDeviceProvider> factory)
        {
            this._owner = owner;
            this._name = name;
            this._factory = factory;

            _toggle = new CheckBox { Content = name };
            _toggle.IsCheckedChanged += OnToggled;
            _state = new TextBlock { Foreground = Brushes.Gray, Margin = new Thickness(28, -6, 0, 0), IsVisible = false };
            _problems = new TextBlock { Foreground = Brushes.Orange, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(28, 0, 0, 0), IsVisible = false };

            Children.Add(_toggle);
            Children.Add(_state);
            Children.Add(_problems);
        }

        #endregion

        #region Methods

        public void Enable() => _toggle.IsChecked = true;

        private async void OnToggled(object? sender, RoutedEventArgs e)
        {
            if (_isReverting) return;

            _toggle.IsEnabled = false;
            try
            {
                if (_toggle.IsChecked == true)
                    await AddAsync();
                else
                    await RemoveAsync();
            }
            catch (Exception ex)
            {
                _owner._log.Add($"{_name}: {ex.GetType().Name}: {ex.Message}");
                SetState("Failed", [new ProviderProblem(null, ProviderProblemKind.Other, ex.Message, ex)]);
                Revert();
            }
            finally
            {
                _toggle.IsEnabled = true;
            }
        }

        private async Task AddAsync()
        {
            IRGBDeviceProvider provider = _factory();
            _provider = provider;
            provider.StateChanged += OnStateChanged;
            _owner.ProviderCreated?.Invoke(provider);

            SetState("Starting ...", []);
            _owner._log.Add($"{_name}: adding");

            try
            {
                ProviderStartResult result = await _owner._surface.AddProviderAsync(provider, options =>
                {
                    options.OwnsProvider = true;
                    options.DeviceAdding = _owner.PlaceDevice;
                });

                SetState(result.State.ToString(), result.Problems);
                _owner._log.Add($"{_name}: added, {result.State}, {result.Devices.Length} device(s), {result.Problems.Length} problem(s)");
            }
            catch
            {
                // the surface doesn't own a provider it couldn't add
                Forget(provider);
                await provider.DisposeAsync();
                _owner.ProviderRemoved?.Invoke(provider);
                throw;
            }
        }

        private async Task RemoveAsync()
        {
            IRGBDeviceProvider? provider = _provider;
            if (provider == null) return;

            Forget(provider);
            await _owner._surface.RemoveProviderAsync(provider);
            _owner.ProviderRemoved?.Invoke(provider);

            SetState("", []);
            _owner._log.Add($"{_name}: removed");
        }

        private void Forget(IRGBDeviceProvider provider)
        {
            provider.StateChanged -= OnStateChanged;
            _provider = null;
        }

        // raised on a thread of the provider
        private void OnStateChanged(object? sender, ProviderStateChangedEventArgs e)
        {
            _owner._log.Add($"{_name}: {e.OldState} -> {e.NewState}{(e.Problem != null ? $" ({e.Problem.Kind}: {e.Problem.Message})" : "")}");
            Dispatcher.UIThread.Post(() =>
            {
                if (sender == _provider)
                    SetState(e.NewState.ToString(), e.Problem != null ? [e.Problem] : []);
            });
        }

        private void SetState(string state, IReadOnlyCollection<ProviderProblem> problems)
        {
            _state.Text = state;
            _state.IsVisible = state.Length > 0;
            _problems.Text = string.Join(Environment.NewLine, problems.Select(problem => $"{problem.Kind}: {problem.Message}"));
            _problems.IsVisible = problems.Count > 0;
        }

        private void Revert()
        {
            _isReverting = true;
            _toggle.IsChecked = _provider != null;
            _isReverting = false;
        }

        #endregion
    }
}
