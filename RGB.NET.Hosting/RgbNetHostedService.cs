using System;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using RGB.NET.Core;

namespace RGB.NET.Hosting;

/// <summary>
/// Starts the providers and the timer of the surface together with the host and stops them in reverse order.
/// </summary>
internal sealed class RgbNetHostedService : IHostedService
{
    #region Properties & Fields

    private readonly IServiceProvider _serviceProvider;
    private readonly RgbNetConfiguration _configuration;
    private readonly ILogger _logger;

    private readonly RGBSurface _surface;
    private ImmutableArray<IRGBDeviceProvider> _providers = [];
    private TimerUpdateTrigger? _trigger;

    #endregion

    #region Constructors

    public RgbNetHostedService(IServiceProvider serviceProvider, RgbNetConfiguration configuration, RGBSurface surface, ILoggerFactory? loggerFactory = null)
    {
        this._serviceProvider = serviceProvider;
        this._configuration = configuration;
        this._surface = surface;
        this._logger = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<RgbNetHostedService>();
    }

    #endregion

    #region Methods

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        // All are created first, so invalid options fail the start before a device is touched
        IRGBDeviceProvider[] providers = new IRGBDeviceProvider[_configuration.Providers.Count];
        for (int i = 0; i < providers.Length; i++)
            providers[i] = _configuration.Providers[i].Resolve(_serviceProvider);

        Task<ProviderStartResult>[] starts = new Task<ProviderStartResult>[providers.Length];
        for (int i = 0; i < providers.Length; i++)
            starts[i] = _surface.AddProviderAsync(providers[i], ConfigureAttach, cancellationToken);

        try
        {
            await Task.WhenAll(starts).ConfigureAwait(false);
        }
        catch
        {
            for (int i = providers.Length - 1; i >= 0; i--)
                if (starts[i].IsCompletedSuccessfully)
                    await StopProviderAsync(providers[i], CancellationToken.None).ConfigureAwait(false);

            throw;
        }

        for (int i = 0; i < providers.Length; i++)
        {
            ProviderStartResult result = starts[i].Result;
            _logger.ProviderAdded(providers[i].Name, result.State, result.Devices.Length);

            if (result.State != ProviderState.Ready)
                foreach (ProviderProblem problem in result.Problems)
                    _logger.ProviderStartProblem(problem.Exception, providers[i].Name, result.State, problem.Message);
        }

        _providers = [.. providers];

        if (_configuration.UpdatesPerSecond is { } updatesPerSecond)
            _trigger = _surface.StartUpdating(updatesPerSecond);
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_trigger != null)
        {
            _surface.RemoveUpdateTrigger(_trigger);
            _trigger = null;
        }

        ImmutableArray<IRGBDeviceProvider> providers = _providers;
        _providers = [];

        for (int i = providers.Length - 1; i >= 0; i--)
            await StopProviderAsync(providers[i], cancellationToken).ConfigureAwait(false);
    }

    private async Task StopProviderAsync(IRGBDeviceProvider provider, CancellationToken cancellationToken)
    {
        try
        {
            await _surface.RemoveProviderAsync(provider, cancellationToken).ConfigureAwait(false);
            await provider.StopAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            _logger.ProviderStopFailed(ex, provider.Name);
        }
    }

    private void ConfigureAttach(ProviderAttachOptions options)
    {
        foreach (Action<IServiceProvider, ProviderAttachOptions> configure in _configuration.AttachConfigurations)
            configure(_serviceProvider, options);
    }

    #endregion
}
