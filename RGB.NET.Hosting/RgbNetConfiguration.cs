using System;
using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using RGB.NET.Core;

namespace RGB.NET.Hosting;

/// <summary>
/// Holds everything configured with the <see cref="RgbNetBuilder"/>.
/// </summary>
/// <remarks>
/// It is registered as a singleton. Repeated calls of AddRgbNet add to the same configuration.
/// </remarks>
internal sealed class RgbNetConfiguration
{
    #region Constants

    internal const double DEFAULT_UPDATES_PER_SECOND = 30;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the providers in the order they were added.
    /// </summary>
    public List<ProviderRegistration> Providers { get; } = [];

    /// <summary>
    /// Gets the actions configuring how every provider is added to the surface, in the order they were added.
    /// </summary>
    public List<Action<IServiceProvider, ProviderAttachOptions>> AttachConfigurations { get; } = [];

    /// <summary>
    /// Gets or sets the number of frames per second of the timer of the surface.
    /// </summary>
    /// <remarks>
    /// If <c>null</c> the timer is not started.
    /// </remarks>
    public double? UpdatesPerSecond { get; set; } = DEFAULT_UPDATES_PER_SECOND;

    #endregion
}

/// <summary>
/// Represents a provider added with the <see cref="RgbNetBuilder"/>.
/// </summary>
/// <remarks>
/// It is the key of the keyed singleton holding the provider.
/// </remarks>
internal sealed class ProviderRegistration
{
    #region Methods

    /// <summary>
    /// Gets the provider of this registration from the specified container.
    /// </summary>
    /// <remarks>
    /// It is created on the first call.
    /// </remarks>
    /// <param name="serviceProvider">The container.</param>
    /// <returns>The provider.</returns>
    public IRGBDeviceProvider Resolve(IServiceProvider serviceProvider) => serviceProvider.GetRequiredKeyedService<IRGBDeviceProvider>(this);

    #endregion
}
