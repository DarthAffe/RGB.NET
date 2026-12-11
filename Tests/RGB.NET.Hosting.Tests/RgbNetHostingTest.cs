using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Core;
using RGB.NET.Devices.Debug;
using RGB.NET.Layout;

namespace RGB.NET.Hosting.Tests;

[TestClass]
public class RgbNetHostingTest
{
    #region Constants

    private static readonly TimeSpan WAIT = TimeSpan.FromSeconds(10);

    #endregion

    #region Tests

    [TestMethod]
    public void AddRgbNetRegistersTheSurfaceAndOneHostedService()
    {
        ServiceCollection services = new();
        services.AddRgbNet(rgb => rgb.AddProvider<TestProvider, TestProviderOptions>(x => x.Label = "A"));
        services.AddRgbNet(rgb => rgb.AddProvider<TestProvider, TestProviderOptions>(x => x.Label = "B"));

        using ServiceProvider serviceProvider = Build(services);

        Assert.AreSame(serviceProvider.GetRequiredService<RGBSurface>(), serviceProvider.GetRequiredService<RGBSurface>());
        Assert.HasCount(1, serviceProvider.GetServices<IHostedService>());
        CollectionAssert.AreEqual(new[] { "A", "B" }, Labels(serviceProvider.GetServices<IRGBDeviceProvider>()));
    }

    [TestMethod]
    public void EveryAddedProviderIsASingletonOfItsOwn()
    {
        ServiceCollection services = new();
        services.AddRgbNet(rgb => rgb.AddProvider<TestProvider, TestProviderOptions>(x => x.Label = "A")
                                     .AddProvider<TestProvider, TestProviderOptions>(x => x.Label = "B"));

        using ServiceProvider serviceProvider = Build(services);

        IRGBDeviceProvider[] providers = [.. serviceProvider.GetServices<IRGBDeviceProvider>()];
        CollectionAssert.AreEqual(new[] { "A", "B" }, Labels(providers));
        CollectionAssert.AreEqual(providers, serviceProvider.GetServices<IRGBDeviceProvider>().ToArray());

        // The type resolves to the last one added
        Assert.AreSame(providers[1], serviceProvider.GetRequiredService<TestProvider>());
    }

    [TestMethod]
    public void ProvidersGetTheirOptionsAndServicesFromTheContainer()
    {
        ServiceCollection services = new();
        services.AddLogging();
        services.AddSingleton<CallLog>();
        services.AddRgbNet(rgb => rgb.AddProvider<TestProvider, TestProviderOptions>(x => x.Number = 3));

        using ServiceProvider serviceProvider = Build(services);
        TestProvider provider = serviceProvider.GetRequiredService<TestProvider>();

        Assert.AreEqual(3, provider.CurrentOptions.Number);
        Assert.AreSame(serviceProvider.GetRequiredService<CallLog>(), provider.Log);
        Assert.AreSame(serviceProvider.GetRequiredService<ILoggerFactory>(), provider.LoggerFactory);
    }

    [TestMethod]
    public void OptionsAreBoundToTheConfigurationBeforeTheyAreConfigured()
    {
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string>
                                                                  {
                                                                      ["RgbNet:Test:Label"] = "Bound",
                                                                      ["RgbNet:Test:Number"] = "1",
                                                                      ["RgbNet:Test:DeviceTypes"] = "Keyboard, Mouse",
                                                                      ["RgbNet:Test:StartTimeout"] = "00:00:02",
                                                                      ["RgbNet:Test:Watch:Debounce"] = "00:00:00.5",
                                                                      ["RgbNet:Test:Watch:FallbackPollInterval"] = "-00:00:00.001",
                                                                  })
                                                                  .Build();

        ServiceCollection services = new();
        services.AddRgbNet(rgb => rgb.AddProvider<TestProvider, TestProviderOptions>(configuration.GetSection("RgbNet:Test"), x => x.Number++));

        using ServiceProvider serviceProvider = Build(services);
        TestProviderOptions options = serviceProvider.GetRequiredService<TestProvider>().CurrentOptions;

        Assert.AreEqual("Bound", options.Label);
        Assert.AreEqual(2, options.Number);
        Assert.AreEqual(RGBDeviceType.Keyboard | RGBDeviceType.Mouse, options.DeviceTypes);
        Assert.AreEqual(TimeSpan.FromSeconds(2), options.StartTimeout);
        Assert.AreEqual(TimeSpan.FromMilliseconds(500), options.Watch.Debounce);
        Assert.AreEqual(Timeout.InfiniteTimeSpan, options.Watch.FallbackPollInterval);
    }

    [TestMethod]
    [DataRow("RgbNet:Test:Lable")]
    [DataRow("RgbNet:Test:Watch:Debounc")]
    public void UnknownKeysInTheConfigurationFail(string key)
    {
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string> { [key] = "1" }).Build();

        ServiceCollection services = new();
        services.AddRgbNet(rgb => rgb.AddProvider<TestProvider, TestProviderOptions>(configuration.GetSection("RgbNet:Test")));

        using ServiceProvider serviceProvider = Build(services);

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(serviceProvider.GetRequiredService<TestProvider>);
        Assert.Contains(key.Split(':')[^1], exception.Message);
    }

    [TestMethod]
    public void ArgumentsAreChecked()
    {
        ServiceCollection services = new();
        services.AddRgbNet(rgb =>
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => rgb.UpdatesPerSecond(0));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => rgb.UpdatesPerSecond(double.NaN));
            Assert.ThrowsExactly<ArgumentNullException>(() => rgb.AddProvider<TestProvider, TestProviderOptions>((IConfiguration)null));
            Assert.ThrowsExactly<ArgumentNullException>(() => rgb.ConfigureSurface(null));
            Assert.ThrowsExactly<ArgumentNullException>(() => rgb.ConfigureAttach(null));
            Assert.ThrowsExactly<ArgumentNullException>(() => rgb.OnDeviceAdding(null));

            // Options of another type do not compile: rgb.AddProvider<TestProvider, RGBDeviceProviderOptions>()
        });

        Assert.ThrowsExactly<ArgumentNullException>(() => ((IServiceCollection)null).AddRgbNet());
    }

    [TestMethod]
    public async Task TheHostStartsAndStopsProvidersAndTimer()
    {
        TestLoggerProvider logger = new();
        CallLog log = new();
        int triggersDuringStart = -1;
        RGBSurface surface = null;

        HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Logging.AddProvider(logger);
        builder.Services.AddSingleton(log);
        builder.Services.AddRgbNet(rgb => rgb.AddProvider<TestProvider, TestProviderOptions>(x => x.Label = "A")
                                             .AddProvider<TestProvider, TestProviderOptions>(x =>
                                             {
                                                 x.Label = "B";
                                                 x.Connect = (_, _) =>
                                                 {
                                                     triggersDuringStart = surface.UpdateTriggers.Length;
                                                     return Task.CompletedTask;
                                                 };
                                             })
                                             .AddProvider<TestProvider, TestProviderOptions>(x => x.Label = "C")
                                             .UpdatesPerSecond(60));

        using IHost host = builder.Build();
        surface = host.Services.GetRequiredService<RGBSurface>();

        await host.StartAsync();

        IRGBDeviceProvider[] providers = [.. host.Services.GetServices<IRGBDeviceProvider>()];
        CollectionAssert.AreEqual(providers, surface.Providers.ToArray());
        Assert.IsTrue(providers.All(x => x.State == ProviderState.Ready));
        Assert.AreEqual(3, logger.Entries.Count(x => x.EventId == 15000));

        // The timer starts after the providers
        Assert.AreEqual(0, triggersDuringStart);
        TimerUpdateTrigger trigger = Assert.IsInstanceOfType<TimerUpdateTrigger>(surface.UpdateTriggers.Single());
        Assert.AreEqual(TimeSpan.FromTicks(166667), trigger.Interval);
        Assert.IsTrue(trigger.IsRunning);

        while (log.Calls.TryDequeue(out _)) { }
        await host.StopAsync();

        Assert.IsEmpty(surface.UpdateTriggers);
        Assert.IsFalse(trigger.IsRunning);
        Assert.IsEmpty(surface.Providers);
        Assert.IsTrue(providers.All(x => x.State == ProviderState.Stopped));

        // They are stopped concurrently
        CollectionAssert.AreEquivalent(new[] { "disconnect A", "disconnect B", "disconnect C" }, log.Calls.ToArray());
    }

    [TestMethod]
    public async Task AHangingProviderDoesNotHoldUpTheOthersOnStop()
    {
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestLoggerProvider logger = new();
        CallLog log = new();

        ServiceCollection services = new();
        services.AddLogging(x => x.AddProvider(logger));
        services.AddSingleton(log);
        services.AddRgbNet(rgb => rgb.AddProvider<TestProvider, TestProviderOptions>(x => x.Label = "A")
                                     .AddProvider<TestProvider, TestProviderOptions>(x =>
                                     {
                                         x.Label = "Hanging";
                                         x.Disconnect = _ => release.Task;
                                     })
                                     .AddProvider<TestProvider, TestProviderOptions>(x => x.Label = "C"));

        await using ServiceProvider serviceProvider = Build(services);
        IHostedService service = serviceProvider.GetRequiredService<IHostedService>();
        RGBSurface surface = serviceProvider.GetRequiredService<RGBSurface>();
        IRGBDeviceProvider[] providers = [.. serviceProvider.GetServices<IRGBDeviceProvider>()];

        await service.StartAsync(CancellationToken.None);

        using CancellationTokenSource timeout = new(WAIT);
        using CancellationTokenSource cancellation = new();
        Task stop = service.StopAsync(cancellation.Token);

        // The others are stopped while the hanging one waits for its SDK
        while (!log.Calls.Contains("disconnect A") || !log.Calls.Contains("disconnect C"))
            await Task.Delay(10, timeout.Token);

        Assert.IsEmpty(surface.Providers);
        Assert.IsFalse(stop.IsCompleted);

        // The host gives up waiting, the stop goes on in the background
        await cancellation.CancelAsync();
        await stop.WaitAsync(WAIT);

        Assert.AreEqual(ProviderState.Stopped, providers[0].State);
        Assert.AreEqual(ProviderState.Stopping, providers[1].State);
        Assert.AreEqual(ProviderState.Stopped, providers[2].State);
        (int _, LogLevel level, string message) = logger.Entries.Single(x => x.EventId == 15003);
        Assert.AreEqual(LogLevel.Warning, level);
        Assert.Contains("'Hanging'", message);

        release.SetResult();
        while (providers[1].State != ProviderState.Stopped)
            await Task.Delay(10, timeout.Token);
    }

    [TestMethod]
    public async Task TheSurfaceNeverOwnsTheProviders()
    {
        List<ProviderAttachOptions> attached = [];

        ServiceCollection services = new();
        services.AddRgbNet(rgb => rgb.AddProvider<TestProvider, TestProviderOptions>()
                                     .ConfigureAttach(x =>
                                     {
                                         x.OwnsProvider = true;
                                         attached.Add(x);
                                     })
                                     .UseManualUpdates());

        await using ServiceProvider serviceProvider = Build(services);
        IHostedService service = serviceProvider.GetRequiredService<IHostedService>();
        TestProvider provider = serviceProvider.GetRequiredService<TestProvider>();

        await service.StartAsync(CancellationToken.None);
        Assert.IsFalse(attached.Single().OwnsProvider);

        // Removing it from the surface does not dispose it, the container does that
        await service.StopAsync(CancellationToken.None);
        Assert.AreEqual(ProviderState.Ready, (await provider.StartAsync()).State);
        await provider.StopAsync();
    }

    [TestMethod]
    public async Task ProvidersStartConcurrently()
    {
        TaskCompletionSource aConnecting = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource bConnecting = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestLoggerProvider logger = new();

        ServiceCollection services = new();
        services.AddLogging(x => x.AddProvider(logger));
        services.AddRgbNet(rgb => rgb.AddProvider<TestProvider, TestProviderOptions>(x =>
                                     {
                                         x.Label = "A";
                                         x.StartTimeout = WAIT;
                                         x.Connect = (_, token) => ConnectBoth(aConnecting, bConnecting, token);
                                     })
                                     .AddProvider<TestProvider, TestProviderOptions>(x =>
                                     {
                                         x.Label = "B";
                                         x.StartTimeout = WAIT;
                                         x.Connect = (_, token) => ConnectBoth(bConnecting, aConnecting, token);
                                     }));

        await using ServiceProvider serviceProvider = Build(services);
        IHostedService service = serviceProvider.GetRequiredService<IHostedService>();

        // One after another, A would wait for B until its start times out and would be added while still connecting
        await service.StartAsync(CancellationToken.None);

        string[] added = [.. logger.Entries.Where(x => x.EventId == 15000).Select(x => x.Message)];
        Assert.HasCount(2, added);
        Assert.IsTrue(added.All(x => x.Contains($"state {ProviderState.Ready}", StringComparison.Ordinal)), string.Join(Environment.NewLine, added));
        await service.StopAsync(CancellationToken.None);

        static async Task ConnectBoth(TaskCompletionSource own, TaskCompletionSource other, CancellationToken token)
        {
            own.TrySetResult();
            await other.Task.WaitAsync(token);
        }
    }

    [TestMethod]
    public async Task AProviderNotStartingInTimeDoesntBlockTheStart()
    {
        TestLoggerProvider logger = new();

        ServiceCollection services = new();
        services.AddLogging(x => x.AddProvider(logger));
        services.AddRgbNet(rgb => rgb.AddProvider<TestProvider, TestProviderOptions>(x =>
                                     {
                                         x.Label = "Hanging";
                                         x.StartTimeout = TimeSpan.FromMilliseconds(200);
                                         x.Connect = (_, token) => Task.Delay(Timeout.Infinite, token);
                                     })
                                     .AddProvider<TestProvider, TestProviderOptions>(x => x.Label = "B"));

        await using ServiceProvider serviceProvider = Build(services);
        IHostedService service = serviceProvider.GetRequiredService<IHostedService>();
        RGBSurface surface = serviceProvider.GetRequiredService<RGBSurface>();

        await service.StartAsync(CancellationToken.None).WaitAsync(WAIT);

        IRGBDeviceProvider[] providers = [.. serviceProvider.GetServices<IRGBDeviceProvider>()];
        Assert.AreEqual(ProviderState.Connecting, providers[0].State);
        Assert.AreEqual(ProviderState.Ready, providers[1].State);

        // It stays added and keeps trying
        Assert.HasCount(2, surface.Providers);
        Assert.HasCount(1, surface.UpdateTriggers);

        // Only the provider that is not ready reports its problems
        (int _, LogLevel level, string message) = logger.Entries.Single(x => x.EventId == 15002);
        Assert.AreEqual(LogLevel.Warning, level);
        Assert.StartsWith($"Provider 'Hanging' is not ready ({ProviderState.Connecting})", message);

        await service.StopAsync(CancellationToken.None).WaitAsync(WAIT);
        Assert.IsTrue(providers.All(x => x.State == ProviderState.Stopped));
    }

    [TestMethod]
    public async Task ACanceledStartStopsTheProviders()
    {
        TaskCompletionSource hanging = new(TaskCreationOptions.RunContinuationsAsynchronously);

        ServiceCollection services = new();
        services.AddRgbNet(rgb => rgb.AddProvider<TestProvider, TestProviderOptions>(x => x.Label = "A")
                                     .AddProvider<TestProvider, TestProviderOptions>(x =>
                                     {
                                         x.Label = "Hanging";
                                         x.StartTimeout = Timeout.InfiniteTimeSpan;
                                         x.Connect = (_, token) =>
                                         {
                                             hanging.TrySetResult();
                                             return Task.Delay(Timeout.Infinite, token);
                                         };
                                     }));

        await using ServiceProvider serviceProvider = Build(services);
        IHostedService service = serviceProvider.GetRequiredService<IHostedService>();
        RGBSurface surface = serviceProvider.GetRequiredService<RGBSurface>();
        IRGBDeviceProvider[] providers = [.. serviceProvider.GetServices<IRGBDeviceProvider>()];

        using CancellationTokenSource cancellation = new();
        Task start = service.StartAsync(cancellation.Token);

        await hanging.Task.WaitAsync(WAIT);
        while (providers[0].State != ProviderState.Ready)
            await Task.Delay(10);

        await cancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => start.WaitAsync(WAIT));

        Assert.IsEmpty(surface.Providers);
        Assert.IsEmpty(surface.UpdateTriggers);
        Assert.IsTrue(providers.All(x => x.State == ProviderState.Stopped));
    }

    [TestMethod]
    public async Task InvalidOptionsFailTheStartBeforeAProviderStarts()
    {
        CallLog log = new();

        ServiceCollection services = new();
        services.AddSingleton(log);
        services.AddRgbNet(rgb => rgb.AddProvider<TestProvider, TestProviderOptions>(x => x.Label = "A")
                                     .AddProvider<TestProvider, TestProviderOptions>(x => x.StartTimeout = TimeSpan.Zero));

        await using ServiceProvider serviceProvider = Build(services);
        IHostedService service = serviceProvider.GetRequiredService<IHostedService>();

        await Assert.ThrowsAsync<ArgumentException>(() => service.StartAsync(CancellationToken.None));

        Assert.IsEmpty(log.Calls);
        Assert.IsEmpty(serviceProvider.GetRequiredService<RGBSurface>().Providers);
    }

    [TestMethod]
    public async Task DevicesAreAttachedWithTheAttachConfiguration()
    {
        ConcurrentQueue<string> calls = new();
        IServiceProvider callbackServices = null;

        ServiceCollection services = new();
        services.AddRgbNet(rgb => rgb.AddProvider<DebugDeviceProvider, DebugDeviceProviderOptions>()
                                     .ConfigureAttach(x => x.DeviceAdding += device => calls.Enqueue($"attach {device.Id.HardwareKey}"))
                                     .OnDeviceAdding((serviceProvider, device) =>
                                     {
                                         callbackServices = serviceProvider;
                                         calls.Enqueue($"callback {device.Id.HardwareKey}");
                                     })
                                     .ConfigureAttach(x => x.Filter = device => device.Id.HardwareKey != "hidden")
                                     .UseManualUpdates());

        await using ServiceProvider serviceProvider = Build(services);
        IHostedService service = serviceProvider.GetRequiredService<IHostedService>();
        RGBSurface surface = serviceProvider.GetRequiredService<RGBSurface>();

        DebugDeviceProvider provider = serviceProvider.GetRequiredService<DebugDeviceProvider>();
        provider.SimulateArrive(new DeviceLayout { Leds = [new LedLayout { Id = "Keyboard_A", Width = 10, Height = 10 }] }, "keyboard");
        provider.SimulateArrive(new DeviceLayout { Leds = [new LedLayout { Id = "Keyboard_B", Width = 10, Height = 10 }] }, "hidden");

        await service.StartAsync(CancellationToken.None);

        Assert.AreEqual("keyboard", surface.Devices.Single().Id.HardwareKey);
        CollectionAssert.AreEqual(new[] { "attach keyboard", "callback keyboard" }, calls.ToArray());
        Assert.AreSame(surface, callbackServices.GetRequiredService<RGBSurface>());
        Assert.IsEmpty(surface.UpdateTriggers);

        await service.StopAsync(CancellationToken.None);
        Assert.IsEmpty(surface.Devices);
    }

    [TestMethod]
    public async Task TheSurfaceIsCreatedWithItsOptions()
    {
        CountingContext context = new();

        ServiceCollection services = new();
        services.AddRgbNet(rgb => rgb.AddProvider<DebugDeviceProvider, DebugDeviceProviderOptions>()
                                     .ConfigureSurface(x => x.EventContext = context)
                                     .UseManualUpdates());

        await using ServiceProvider serviceProvider = Build(services);
        IHostedService service = serviceProvider.GetRequiredService<IHostedService>();
        RGBSurface surface = serviceProvider.GetRequiredService<RGBSurface>();

        Assert.AreSame(context, serviceProvider.GetRequiredService<IOptions<SurfaceOptions>>().Value.EventContext);

        int changes = 0;
        surface.DevicesChanged += (_, _) => changes++;

        serviceProvider.GetRequiredService<DebugDeviceProvider>().SimulateArrive(new DeviceLayout { Leds = [new LedLayout { Id = "Keyboard_A" }] }, "keyboard");
        await service.StartAsync(CancellationToken.None);

        // The context runs the posts right away
        Assert.AreEqual(1, changes);
        Assert.AreEqual(1, context.Posts);
        await service.StopAsync(CancellationToken.None);
    }

    [TestMethod]
    public async Task StoppingWithoutStartDoesNothing()
    {
        ServiceCollection services = new();
        services.AddRgbNet(rgb => rgb.AddProvider<TestProvider, TestProviderOptions>());

        await using ServiceProvider serviceProvider = Build(services);

        await serviceProvider.GetRequiredService<IHostedService>().StopAsync(CancellationToken.None);
        Assert.AreEqual(ProviderState.Stopped, serviceProvider.GetRequiredService<TestProvider>().State);
    }

    #endregion

    #region Helper

    private static ServiceProvider Build(IServiceCollection services) => services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

    private static string[] Labels(IEnumerable<IRGBDeviceProvider> providers) => [.. providers.Cast<TestProvider>().Select(x => x.CurrentOptions.Label)];

    private sealed class CountingContext : SynchronizationContext
    {
        private int _posts;
        public int Posts => Volatile.Read(ref _posts);

        public override void Post(SendOrPostCallback d, object state)
        {
            Interlocked.Increment(ref _posts);
            d(state);
        }
    }

    #endregion
}
