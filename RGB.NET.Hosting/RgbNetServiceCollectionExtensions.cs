// ReSharper disable UnusedMember.Global

using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RGB.NET.Core;

namespace RGB.NET.Hosting;

/// <summary>
/// Offers the extensions adding RGB.NET to a service collection.
/// </summary>
public static class RgbNetServiceCollectionExtensions
{
    #region Methods

    /// <summary>
    /// Adds the <see cref="RGBSurface"/> and a hosted service running the providers together with the host.
    /// </summary>
    /// <remarks>
    /// The surface is a singleton, the hosted service starts and stops the providers and the timer of the surface.
    /// On start the providers are created first, then they are started and attached concurrently, each bounded by its <see cref="RGBDeviceProviderOptions.StartTimeout"/>, and then the timer is started.
    /// On stop the timer is stopped first, then all providers are detached and stopped concurrently.
    /// If the host stops waiting, the providers that are not stopped yet go on stopping in the background.
    /// Calling it again adds to the same configuration.
    /// </remarks>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">The action configuring RGB.NET.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddRgbNet(this IServiceCollection services, Action<RgbNetBuilder>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        RgbNetConfiguration? configuration = FindConfiguration(services);
        if (configuration == null)
        {
            configuration = new RgbNetConfiguration();
            services.AddSingleton(configuration);
            services.AddOptions();
            services.TryAddSingleton(serviceProvider => new RGBSurface(serviceProvider.GetRequiredService<IOptions<SurfaceOptions>>().Value, serviceProvider.GetService<ILoggerFactory>()));
            services.AddHostedService<RgbNetHostedService>();
        }

        configure?.Invoke(new RgbNetBuilder(services, configuration));
        return services;
    }

    private static RgbNetConfiguration? FindConfiguration(IServiceCollection services)
    {
        foreach (ServiceDescriptor descriptor in services)
            if (!descriptor.IsKeyedService && (descriptor.ServiceType == typeof(RgbNetConfiguration)) && (descriptor.ImplementationInstance is RgbNetConfiguration configuration))
                return configuration;

        return null;
    }

    #endregion
}
