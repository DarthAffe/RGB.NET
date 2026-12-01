using System.Threading;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using RGB.NET.Core;

namespace RGB.NET.Samples.Playground;

/// <inheritdoc />
internal sealed class App : Application
{
    #region Methods

    /// <inheritdoc />
    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
    }

    /// <inheritdoc />
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // the structural events of the surface are raised on the UI thread
            AvaloniaSynchronizationContext.InstallIfNeeded();
            RGBSurface surface = new(new SurfaceOptions { EventContext = SynchronizationContext.Current });

            desktop.Exit += (_, _) => surface.Dispose();
            desktop.MainWindow = new MainWindow(surface);
        }

        base.OnFrameworkInitializationCompleted();
    }

    #endregion
}
