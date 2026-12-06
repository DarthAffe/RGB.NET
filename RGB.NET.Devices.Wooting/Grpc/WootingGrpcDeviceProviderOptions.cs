using System;
using System.Collections.Generic;
using System.Threading;
using RGB.NET.Core;

namespace RGB.NET.Devices.Wooting;

/// <inheritdoc />
/// <summary>
/// Represents the options of the <see cref="WootingGrpcDeviceProvider"/>.
/// </summary>
public sealed class WootingGrpcDeviceProviderOptions : RGBDeviceProviderOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the address of the Wooting RGB gRPC-service.
    /// </summary>
    public Uri Address { get; set; } = new("http://127.0.0.1:50051");

    /// <summary>
    /// Gets or sets the time the service may take to answer a request.
    /// </summary>
    /// <remarks>
    /// A request that is not answered in time fails.
    /// </remarks>
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(1);

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void AddProblems(ICollection<OptionsProblem> problems)
    {
        base.AddProblems(problems);

        if ((Address == null) || !Address.IsAbsoluteUri || ((Address.Scheme != Uri.UriSchemeHttp) && (Address.Scheme != Uri.UriSchemeHttps)))
            problems.Add(new OptionsProblem(null, nameof(Address), $"{nameof(Address)} needs to be an absolute http or https address."));
        if ((RequestTimeout <= TimeSpan.Zero) && (RequestTimeout != Timeout.InfiniteTimeSpan))
            problems.Add(new OptionsProblem(null, nameof(RequestTimeout), $"{nameof(RequestTimeout)} needs to be positive or infinite."));
    }

    #endregion
}
