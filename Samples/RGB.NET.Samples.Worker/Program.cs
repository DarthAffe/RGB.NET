using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RGB.NET.Hosting;
using RGB.NET.Samples;
using RGB.NET.Samples.Worker;

// Runs a rainbow over all devices until the host is stopped (Ctrl+C).
// The providers and the frame rate are read from the section RgbNet of appsettings.json, the command line can override them, for example:
// RGB.NET.Samples.Worker --RgbNet:Providers:0=corsair --RgbNet:UpdatesPerSecond=60
HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);
IConfigurationSection rgbNet = builder.Configuration.GetSection("RgbNet");

// the hosted service of RGB.NET is added first, so the providers are started before the rainbow
builder.Services.AddRgbNet(rgb => rgb.AddProviders(rgbNet)
                                     .UpdatesPerSecond(rgbNet.GetValue("UpdatesPerSecond", 30.0)));
builder.Services.AddHostedService<RainbowService>();

using IHost host = builder.Build();
await host.RunAsync();
