using System;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Threading;
using RGB.NET.Core;
using RGB.NET.Rendering;

namespace RGB.NET.Samples.Playground;

/// <summary>
/// Represents the effect drawn on all LEDs of the surface and the rate of the updates.
/// </summary>
internal sealed class EffectPanel : UserControl
{
    #region Constants

    private static readonly string[] EFFECTS = ["Off", "Solid color", "Flashing", "Rainbow", "Moving rainbow", "Spinning rainbow", "Noise"];

    #endregion

    #region Properties & Fields

    private readonly RGBSurface _surface;
    private readonly SurfaceLedGroup _group;
    private TimerUpdateTrigger _trigger;

    private readonly ComboBox _effect;
    private readonly Slider _hue;
    private readonly Slider _brightness;

    private readonly Slider _rate;
    private readonly TextBlock _rateText;
    private readonly Button _pause;

    private readonly TextBlock _stats;

    #endregion

    #region Constructors

    public EffectPanel(RGBSurface surface)
    {
        this._surface = surface;

        _group = new SurfaceLedGroup(surface);

        _effect = new ComboBox { ItemsSource = EFFECTS, SelectedIndex = 4, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
        _effect.SelectionChanged += (_, _) => ApplyEffect();
        _hue = Ui.Slider(0, 360, 0);
        _hue.ValueChanged += (_, _) => ApplyHue();
        _brightness = Ui.Slider(0, 1, 1);
        _brightness.ValueChanged += (_, _) => ApplyBrightness();
        _rate = Ui.Slider(1, 120, 60);
        _rate.ValueChanged += (_, _) => ApplyRate();
        _rateText = new TextBlock();
        _pause = Ui.Button("Pause", TogglePause);
        _stats = Ui.Hint();

        StackPanel panel = new() { Spacing = 6 };
        panel.Children.Add(Ui.Header("Effect"));
        panel.Children.Add(_effect);
        panel.Children.Add(Ui.Labeled("Hue", _hue));
        panel.Children.Add(Ui.Labeled("Brightness", _brightness));
        panel.Children.Add(Ui.Header("Updates"));
        panel.Children.Add(Ui.Labeled("Per second", _rate));
        panel.Children.Add(Ui.Buttons(_pause, _rateText));
        panel.Children.Add(_stats);
        Content = panel;

        _trigger = surface.StartUpdating(_rate.Value);
        ApplyEffect();
        ApplyRate();

        DispatcherTimer statsTimer = new(TimeSpan.FromMilliseconds(500), DispatcherPriority.Background, (_, _) => UpdateStats());
        statsTimer.Start();
    }

    #endregion

    #region Methods

    private void ApplyEffect()
    {
        Color color = HueColor();
        IBrush brush = _effect.SelectedIndex switch
        {
            0 => new SolidColorBrush(Color.FromRgb(0, 0, 0)),
            1 => new SolidColorBrush(color),
            2 => Flashing(color),
            3 => new TextureBrush(new LinearGradientTexture(new RainbowGradient())),
            4 => new TextureBrush(new LinearGradientTexture(Moving(new RainbowGradient()))),
            5 => new TextureBrush(new ConicalGradientTexture(Moving(new RainbowGradient()))),
            _ => new TextureBrush(new NoiseTexture(new RainbowGradient(), new PerlinNoise()))
        };

        brush.Brightness = (float)_brightness.Value;
        _group.Brush = brush;
    }

    private static SolidColorBrush Flashing(Color color)
    {
        SolidColorBrush brush = new(color);
        brush.AddDecorator(new FlashDecorator());
        return brush;
    }

    private static RainbowGradient Moving(RainbowGradient gradient)
    {
        gradient.AddDecorator(new MoveGradientDecorator());
        return gradient;
    }

    private Color HueColor() => Color.FromHsv((float)_hue.Value, 1, 1);

    private void ApplyHue()
    {
        if (_group.Brush is SolidColorBrush brush && (_effect.SelectedIndex != 0))
            brush.Color = HueColor();
    }

    private void ApplyBrightness()
    {
        if (_group.Brush is { } brush)
            brush.Brightness = (float)_brightness.Value;
    }

    private void ApplyRate()
    {
        _rateText.Text = $"{_rate.Value:0} updates/s";
        if (_trigger.IsRunning)
            _trigger = _surface.StartUpdating(_rate.Value);
    }

    private void TogglePause()
    {
        if (_trigger.IsRunning)
            _trigger.Stop();
        else
            _trigger = _surface.StartUpdating(_rate.Value);

        _pause.Content = _trigger.IsRunning ? "Pause" : "Resume";
    }

    private void UpdateStats()
        => _stats.Text = string.Create(CultureInfo.InvariantCulture,
                                       $"Last frame {_trigger.LastFrameDuration.TotalMilliseconds:0.00} ms, {_trigger.SkippedFrames} skipped{Environment.NewLine}{_surface.Devices.Length} devices, {_group.Leds.Length} LEDs");

    #endregion
}
