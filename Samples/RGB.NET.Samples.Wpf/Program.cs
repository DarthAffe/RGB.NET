using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RGB.NET.Core;
using RGB.NET.Hosting;

namespace RGB.NET.Samples.Wpf;

/// <summary>
/// A WPF app on the .NET Generic Host: it lists the providers and devices and colors all LEDs with the hue of a slider.
/// The providers and the frame rate are read from the section RgbNet of appsettings.json.
/// </summary>
internal static class Program
{
    #region Methods

    [STAThread]
    public static void Main(string[] args)
    {
        Application app = new();

        HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);
        IConfigurationSection rgbNet = builder.Configuration.GetSection("RgbNet");

        builder.Services.AddRgbNet(rgb => rgb.AddProviders(rgbNet)
                                             // DevicesChanged and LayoutChanged of the surface are raised on the UI thread
                                             .ConfigureSurface(options => options.EventContext = new DispatcherSynchronizationContext(app.Dispatcher))
                                             .UpdatesPerSecond(rgbNet.GetValue("UpdatesPerSecond", 30.0)));
        builder.Services.AddSingleton<MainWindow>();

        using IHost host = builder.Build();
        MainWindow window = host.Services.GetRequiredService<MainWindow>();

        // The window shows up right away, the providers start in the background
        Task start = Task.CompletedTask;
        window.Loaded += (_, _) => start = StartAsync(host, window);

        bool isStopped = false;
        window.Closing += async (_, e) =>
        {
            if (isStopped) return;

            // The stop is awaited before the window closes, the UI thread stays free meanwhile
            e.Cancel = true;
            window.IsEnabled = false;
            window.Status = "Stopping ...";

            await start;
            await host.StopAsync();

            isStopped = true;
            window.Close();
        };

        app.Run(window);
    }

    private static async Task StartAsync(IHost host, MainWindow window)
    {
        window.Status = "Starting the providers ...";
        try
        {
            // Creates the providers, invalid options in appsettings.json fail here
            await host.StartAsync();
            window.ShowProviders(host.Services.GetServices<IRGBDeviceProvider>());
            window.Status = "Running";
        }
        catch (Exception ex)
        {
            window.Status = $"The start failed: {ex.Message}";
        }
    }

    #endregion
}
