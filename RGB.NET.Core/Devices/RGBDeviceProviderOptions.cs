using System;
using System.Collections.Generic;
using System.Threading;
using RGB.NET.Core.Provider;

namespace RGB.NET.Core;

/// <summary>
/// Represents the options every <see cref="IRGBDeviceProvider"/> supports.
/// </summary>
/// <remarks>
/// Providers derive their own options from this class.
/// The provider copies the values when it is created, so changing the options afterwards has no effect.
/// </remarks>
public class RGBDeviceProviderOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the types of devices the provider loads.
    /// </summary>
    /// <remarks>
    /// A device is loaded if it has any of them.
    /// Devices of other types are not created, so the provider does not take control of them.
    /// Use <see cref="DeviceFilter"/> to decide per device, or <see cref="ProviderAttachOptions.Filter"/> to keep a device loaded but not drawn on a surface.
    /// </remarks>
    public RGBDeviceType DeviceTypes { get; set; } = RGBDeviceType.All;

    /// <summary>
    /// Gets or sets a filter deciding which of the found devices are loaded.
    /// </summary>
    /// <remarks>
    /// If <c>null</c> all devices matching <see cref="DeviceTypes"/> are loaded.
    /// It is only called for devices matching <see cref="DeviceTypes"/>, before they are created. A filtered device is not touched by the provider, for example to leave it to another application.
    /// </remarks>
    public Func<DeviceDescriptor, bool>? DeviceFilter { get; set; }

    /// <summary>
    /// Gets or sets the options for watching devices arrive and depart.
    /// </summary>
    public DeviceWatchOptions Watch { get; set; } = new();

    /// <summary>
    /// Gets or sets the options for connecting the session again after it failed or was lost.
    /// </summary>
    /// <remarks>
    /// Without retries the session ends, and the provider can be started again.
    /// The delay only starts over with <see cref="RetryOptions.InitialDelay"/> after a session that lasted at least <see cref="RetryOptions.MaxDelay"/>.
    /// </remarks>
    public RetryOptions SessionRetry { get; set; } = new();

    /// <summary>
    /// Gets or sets the time the start waits for the session and the first enumeration of devices.
    /// </summary>
    public TimeSpan StartTimeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Gets or sets the minimum time between two writes to a device.
    /// </summary>
    /// <remarks>
    /// If <c>null</c> the default of the provider is used.
    /// </remarks>
    public TimeSpan? MinUpdateInterval { get; set; }

    /// <summary>
    /// Gets or sets the time provider used for watching, retries and the update-loops.
    /// </summary>
    public TimeProvider TimeProvider { get; set; } = TimeProvider.System;

    #endregion

    #region Methods

    /// <summary>
    /// Creates the copy the provider works with.
    /// </summary>
    /// <remarks>
    /// Values and the nested watch and retry options are copied. Derived options holding other mutable objects, like lists, override this to copy them as well.
    /// </remarks>
    /// <returns>The copy of these options.</returns>
    protected internal virtual RGBDeviceProviderOptions Clone()
    {
        RGBDeviceProviderOptions clone = (RGBDeviceProviderOptions)MemberwiseClone();
        clone.Watch = Watch?.Clone()!;
        clone.SessionRetry = SessionRetry?.Clone()!;
        return clone;
    }

    /// <summary>
    /// Gets the problems of these options.
    /// </summary>
    /// <remarks>
    /// The provider checks its copy of the options when it is created.
    /// A definition with a problem is skipped and every start reports it as <see cref="ProviderProblemKind.InvalidConfiguration"/>, the valid definitions are loaded.
    /// Any other problem keeps the provider from being created.
    /// </remarks>
    /// <returns>The problems, empty if the options are valid.</returns>
    public IReadOnlyList<OptionsProblem> GetProblems()
    {
        List<OptionsProblem> problems = [];
        AddProblems(problems);
        return problems;
    }

    /// <summary>
    /// Adds the problems of these options to the specified collection.
    /// </summary>
    /// <remarks>
    /// Derived options call the base and add their own. A definition with a problem is skipped, so it is not checked against the other definitions.
    /// This must not throw, not even for options that are <c>null</c>.
    /// </remarks>
    /// <param name="problems">The collection the problems are added to.</param>
    protected virtual void AddProblems(ICollection<OptionsProblem> problems)
    {
        if (Watch == null) problems.Add(Invalid(nameof(Watch), $"{nameof(Watch)} cannot be null."));
        if (SessionRetry == null) problems.Add(Invalid(nameof(SessionRetry), $"{nameof(SessionRetry)} cannot be null."));
        if (TimeProvider == null) problems.Add(Invalid(nameof(TimeProvider), $"{nameof(TimeProvider)} cannot be null."));
        if ((StartTimeout <= TimeSpan.Zero) && (StartTimeout != Timeout.InfiniteTimeSpan)) problems.Add(Invalid(nameof(StartTimeout), $"{nameof(StartTimeout)} needs to be positive or infinite."));
        if (MinUpdateInterval < TimeSpan.Zero) problems.Add(Invalid(nameof(MinUpdateInterval), $"{nameof(MinUpdateInterval)} cannot be negative."));

        if (Watch != null)
        {
            if (Watch.PollInterval <= TimeSpan.Zero) AddWatchProblem(nameof(DeviceWatchOptions.PollInterval), "needs to be positive.");
            if ((Watch.FallbackPollInterval <= TimeSpan.Zero) && (Watch.FallbackPollInterval != Timeout.InfiniteTimeSpan)) AddWatchProblem(nameof(DeviceWatchOptions.FallbackPollInterval), "needs to be positive or infinite.");
            if (Watch.Debounce < TimeSpan.Zero) AddWatchProblem(nameof(DeviceWatchOptions.Debounce), "cannot be negative.");
            if ((Watch.RemoveAfter < TimeSpan.Zero) && (Watch.RemoveAfter != Timeout.InfiniteTimeSpan)) AddWatchProblem(nameof(DeviceWatchOptions.RemoveAfter), "cannot be negative unless it is infinite.");
            if (Watch.FailuresUntilDisconnected < 1) AddWatchProblem(nameof(DeviceWatchOptions.FailuresUntilDisconnected), "needs to be at least 1.");
            if (Watch.ReconnectRetry == null) AddWatchProblem(nameof(DeviceWatchOptions.ReconnectRetry), "cannot be null.");
        }

        if (SessionRetry != null) AddRetryProblems(problems, SessionRetry, nameof(SessionRetry));
        if (Watch?.ReconnectRetry != null) AddRetryProblems(problems, Watch.ReconnectRetry, $"{nameof(Watch)}.{nameof(DeviceWatchOptions.ReconnectRetry)}");

        void AddWatchProblem(string property, string message)
        {
            string name = $"{nameof(Watch)}.{property}";
            problems.Add(Invalid(name, $"{name} {message}"));
        }
    }

    private static void AddRetryProblems(ICollection<OptionsProblem> problems, RetryOptions retry, string name)
    {
        if (retry.InitialDelay <= TimeSpan.Zero) problems.Add(Invalid($"{name}.{nameof(RetryOptions.InitialDelay)}", $"{name}.{nameof(RetryOptions.InitialDelay)} needs to be positive."));
        if (!(retry.Multiplier >= 1)) problems.Add(Invalid($"{name}.{nameof(RetryOptions.Multiplier)}", $"{name}.{nameof(RetryOptions.Multiplier)} needs to be at least 1."));
        if (retry.MaxDelay < retry.InitialDelay) problems.Add(Invalid($"{name}.{nameof(RetryOptions.MaxDelay)}", $"{name}.{nameof(RetryOptions.MaxDelay)} cannot be shorter than {nameof(RetryOptions.InitialDelay)}."));
    }

    private static OptionsProblem Invalid(string property, string message) => new(null, property, message);

    /// <summary>
    /// Removes the specified definitions from these options.
    /// </summary>
    /// <remarks>
    /// Called on the copy the provider works with, for the definitions <see cref="GetProblems"/> found problems in.
    /// Options with definitions override this, otherwise the invalid definitions are still loaded.
    /// </remarks>
    /// <param name="definitions">The definitions to remove, compared by reference.</param>
    protected internal virtual void RemoveDefinitions(IReadOnlySet<object> definitions) { }

    #endregion
}
