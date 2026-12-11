using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using RGB.NET.Core;
using RGB.NET.Rendering;
using RGB.NET.Samples;

// Lights every device red and lists the devices until Ctrl+C is pressed.
// Usage: RGB.NET.Samples.Console [provider ...] - without arguments all available providers are loaded.
Dictionary<string, Func<IRGBDeviceProvider>> knownProviders = KnownProviders.Create();

string[] available = [.. knownProviders.Keys.Order(StringComparer.Ordinal)];
string[] names = args.Length > 0 ? [.. args.Distinct(StringComparer.OrdinalIgnoreCase)] : available;
string[] unknown = [.. names.Where(name => !knownProviders.ContainsKey(name))];
if (unknown.Length > 0)
{
    Console.Error.WriteLine($"Unknown provider or not available on this platform: {string.Join(", ", unknown)}");
    Console.Error.WriteLine($"Available providers: {string.Join(", ", available)}");
    return 1;
}

CancellationTokenSource quit = new();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    quit.Cancel();
};

await using RGBSurface surface = new();

// Subscribed before the providers start, so no device is missed
surface.DevicesChanged += (_, e) =>
{
    foreach (IRGBDevice device in e.Removed)
        WriteDevice('-', device);

    foreach (IRGBDevice device in e.Added)
        WriteDevice('+', device);
};

// The providers start concurrently, the surface owns and disposes them
IRGBDeviceProvider[] providers = [.. names.Select(name => knownProviders[name]())];

// One handler covers all devices of a provider, also the ones plugged in later
foreach (IRGBDeviceProvider provider in providers)
    provider.DeviceConnectionChanged += OnConnectionChanged;

ProviderStartResult[] results = await Task.WhenAll(providers.Select(provider => surface.AddProviderAsync(provider)));

Console.WriteLine();
for (int i = 0; i < providers.Length; i++)
{
    IRGBDeviceProvider provider = providers[i];
    Console.WriteLine($"{provider.Name,-16}{results[i].State,-13}{results[i].Devices.Length} device(s)");
    foreach (ProviderProblem problem in results[i].Problems)
        Console.WriteLine($"    {problem.Kind}: {problem.Message}");

    provider.StateChanged += (_, e) => Console.WriteLine($"{provider.Name}: {e.NewState}{(e.Problem != null ? $" ({e.Problem.Message})" : "")}");
}

SurfaceLedGroup allLeds = new(surface) { Brush = new SolidColorBrush(Color.FromRgb(255, 0, 0)) };
surface.StartUpdating(updatesPerSecond: 60);

Console.WriteLine();
Console.WriteLine("Press Ctrl+C to quit.");
await Task.Delay(Timeout.Infinite, quit.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
return 0;

static void WriteDevice(char change, IRGBDevice device)
    => Console.WriteLine($"{change} {device.DeviceInfo.DeviceType,-12}{device.DeviceInfo.DeviceName,-36}{device.Leds.Count,4} LEDs  {device.Id}");

static void OnConnectionChanged(object? sender, DeviceConnectionChangedEventArgs e)
    => Console.WriteLine($"  {e.Device.DeviceInfo.DeviceName}: {e.NewState} ({e.Reason})");
