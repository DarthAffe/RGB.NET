// ReSharper disable UnusedMember.Global

using System;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RGB.NET.Core;

namespace RGB.NET.Hosting;

/// <summary>
/// Represents the builder configuring RGB.NET in a service collection.
/// </summary>
/// <remarks>
/// It is passed to <see cref="RgbNetServiceCollectionExtensions.AddRgbNet"/>.
/// </remarks>
public sealed class RgbNetBuilder
{
    #region Constants

    private const string BINDING_MESSAGE = "Binding the options to the configuration uses reflection on the options type. Use the overload without configuration in trimmed or AOT-compiled apps.";

    #endregion

    #region Properties & Fields

    private readonly RgbNetConfiguration _configuration;

    /// <summary>
    /// Gets the service collection RGB.NET is added to.
    /// </summary>
    public IServiceCollection Services { get; }

    #endregion

    #region Constructors

    internal RgbNetBuilder(IServiceCollection services, RgbNetConfiguration configuration)
    {
        this.Services = services;
        this._configuration = configuration;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Adds a provider that is created with the specified options when the host starts.
    /// </summary>
    /// <remarks>
    /// It is a singleton in the container.
    /// The provider is created with <see cref="ActivatorUtilities"/>. The options are passed to its constructor, other parameters like the <c>ILoggerFactory</c> are taken from the container.
    /// A provider type can be added more than once, every call adds its own instance. It can be resolved as <typeparamref name="TProvider"/> (the last one added) and as <see cref="IRGBDeviceProvider"/>.
    /// Each instance needs its own <see cref="IRGBDeviceProvider.Name"/>, the surface does not take two providers with the same name.
    /// </remarks>
    /// <typeparam name="TProvider">The type of the provider.</typeparam>
    /// <typeparam name="TOptions">The type of the options of the provider.</typeparam>
    /// <param name="configure">The action configuring the options.</param>
    /// <returns>This builder.</returns>
    public RgbNetBuilder AddProvider<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TProvider, TOptions>(Action<TOptions>? configure = null)
        where TProvider : class, IRGBDeviceProvider<TOptions>
        where TOptions : RGBDeviceProviderOptions, new()
        => AddProvider<TProvider, TOptions>(() =>
        {
            TOptions options = new();
            configure?.Invoke(options);
            return options;
        });

    /// <summary>
    /// Adds a provider that is created with options bound to the specified configuration when the host starts.
    /// </summary>
    /// <remarks>
    /// It is a singleton in the container.
    /// The configuration is bound first, the action runs after that.
    /// A key without a matching option throws an <see cref="InvalidOperationException"/> when the host starts.
    /// The provider is created with <see cref="ActivatorUtilities"/>. The options are passed to its constructor, other parameters like the <c>ILoggerFactory</c> are taken from the container.
    /// A provider type can be added more than once, every call adds its own instance. It can be resolved as <typeparamref name="TProvider"/> (the last one added) and as <see cref="IRGBDeviceProvider"/>.
    /// Each instance needs its own <see cref="IRGBDeviceProvider.Name"/>, the surface does not take two providers with the same name.
    /// </remarks>
    /// <typeparam name="TProvider">The type of the provider.</typeparam>
    /// <typeparam name="TOptions">The type of the options of the provider.</typeparam>
    /// <param name="configuration">The configuration the options are bound to, for example the section <c>RgbNet:Corsair</c>.</param>
    /// <param name="configure">The action configuring the options.</param>
    /// <returns>This builder.</returns>
    [RequiresUnreferencedCode(BINDING_MESSAGE)]
    [RequiresDynamicCode(BINDING_MESSAGE)]
    public RgbNetBuilder AddProvider<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TProvider, TOptions>(IConfiguration configuration, Action<TOptions>? configure = null)
        where TProvider : class, IRGBDeviceProvider<TOptions>
        where TOptions : RGBDeviceProviderOptions, new()
    {
        ArgumentNullException.ThrowIfNull(configuration);

        return AddProvider<TProvider, TOptions>(() =>
        {
            TOptions options = new();
            configuration.Bind(options, x => x.ErrorOnUnknownConfiguration = true);
            configure?.Invoke(options);
            return options;
        });
    }

    private RgbNetBuilder AddProvider<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TProvider, TOptions>(Func<TOptions> createOptions)
        where TProvider : class, IRGBDeviceProvider<TOptions>
        where TOptions : RGBDeviceProviderOptions
    {
        ProviderRegistration registration = new();

        Services.AddKeyedSingleton<IRGBDeviceProvider>(registration, (serviceProvider, _) => ActivatorUtilities.CreateInstance<TProvider>(serviceProvider, createOptions()));
        Services.AddSingleton(serviceProvider => (TProvider)registration.Resolve(serviceProvider));
        Services.AddSingleton<IRGBDeviceProvider>(registration.Resolve);

        _configuration.Providers.Add(registration);
        return this;
    }

    /// <summary>
    /// Configures the options of the surface.
    /// </summary>
    /// <remarks>
    /// They are read once when the surface is created.
    /// The options are registered with the options pattern, so <c>services.Configure&lt;SurfaceOptions&gt;(...)</c> works as well.
    /// </remarks>
    /// <param name="configure">The action configuring the options.</param>
    /// <returns>This builder.</returns>
    public RgbNetBuilder ConfigureSurface(Action<SurfaceOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);

        Services.Configure(configure);
        return this;
    }

    /// <summary>
    /// Configures how every provider is added to the surface.
    /// </summary>
    /// <remarks>
    /// Use it to apply layouts with <c>options.UseLayouts(resolver)</c> of RGB.NET.Layout.
    /// The actions run in the order they were added, together with the callbacks of <see cref="OnDeviceAdding"/>.
    /// The providers belong to the container, so <see cref="ProviderAttachOptions.OwnsProvider"/> is always set to <c>false</c> after the actions ran.
    /// </remarks>
    /// <param name="configure">The action configuring the options.</param>
    /// <returns>This builder.</returns>
    public RgbNetBuilder ConfigureAttach(Action<ProviderAttachOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);

        _configuration.AttachConfigurations.Add((_, options) => configure(options));
        return this;
    }

    /// <summary>
    /// Adds a callback that runs before a device is attached to the surface.
    /// </summary>
    /// <remarks>
    /// Use it to restore a saved position.
    /// It runs on the thread reporting the device. If it throws, the exception is logged and the device is attached anyway.
    /// </remarks>
    /// <param name="callback">The callback getting the container and the device.</param>
    /// <returns>This builder.</returns>
    public RgbNetBuilder OnDeviceAdding(Action<IServiceProvider, IRGBDevice> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);

        _configuration.AttachConfigurations.Add((serviceProvider, options) => options.DeviceAdding += device => callback(serviceProvider, device));
        return this;
    }

    /// <summary>
    /// Sets the number of frames per second of the timer the surface is updated with.
    /// </summary>
    /// <remarks>
    /// The default is 30.
    /// </remarks>
    /// <param name="rate">The number of frames per second.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The rate is not positive.</exception>
    public RgbNetBuilder UpdatesPerSecond(double rate)
    {
        if (!double.IsFinite(rate) || (rate <= 0)) throw new ArgumentOutOfRangeException(nameof(rate), "The number of updates per second needs to be positive.");

        _configuration.UpdatesPerSecond = rate;
        return this;
    }

    /// <summary>
    /// Does not start the timer of the surface.
    /// </summary>
    /// <remarks>
    /// The app updates the surface itself or adds its own <see cref="IUpdateTrigger"/>.
    /// </remarks>
    /// <returns>This builder.</returns>
    public RgbNetBuilder UseManualUpdates()
    {
        _configuration.UpdatesPerSecond = null;
        return this;
    }

    #endregion
}
