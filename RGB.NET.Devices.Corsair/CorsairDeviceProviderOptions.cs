using System;
using System.Collections.Generic;
using System.Threading;
using RGB.NET.Core;

namespace RGB.NET.Devices.Corsair;

/// <inheritdoc />
/// <summary>
/// Represents the options of the <see cref="CorsairDeviceProvider"/>.
/// </summary>
public sealed class CorsairDeviceProviderOptions : NativeSdkProviderOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets a bool indicating whether exclusive control over the lighting is requested.
    /// </summary>
    /// <remarks>
    /// Otherwise the control is shared with iCUE and other applications using the SDK.
    /// </remarks>
    public bool ExclusiveAccess { get; set; }

    /// <summary>
    /// Gets or sets the time the provider waits for iCUE to accept the connection.
    /// </summary>
    public TimeSpan ConnectionTimeout { get; set; } = TimeSpan.FromMilliseconds(500);

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void AddProblems(ICollection<OptionsProblem> problems)
    {
        base.AddProblems(problems);

        if ((ConnectionTimeout <= TimeSpan.Zero) && (ConnectionTimeout != Timeout.InfiniteTimeSpan))
            problems.Add(new OptionsProblem(null, nameof(ConnectionTimeout), $"{nameof(ConnectionTimeout)} needs to be positive or infinite."));
    }

    #endregion
}
