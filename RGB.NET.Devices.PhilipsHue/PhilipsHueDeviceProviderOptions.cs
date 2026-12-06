using System;
using System.Collections.Generic;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using RGB.NET.Core;

namespace RGB.NET.Devices.PhilipsHue;

/// <inheritdoc />
/// <summary>
/// Represents the options of the <see cref="PhilipsHueDeviceProvider"/>.
/// </summary>
public sealed class PhilipsHueDeviceProviderOptions : RGBDeviceProviderOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the bridges the provider streams to.
    /// </summary>
    /// <remarks>
    /// Bridges are not discovered, every bridge needs a definition with its keys. Every definition is one device.
    /// The bridges are checked every <see cref="DeviceWatchOptions.PollInterval"/>, so bridges that are offline for a while are found again.
    /// </remarks>
    public List<PhilipsHueBridgeDefinition> BridgeDefinitions { get; set; } = [];

    /// <summary>
    /// Gets or sets the time a bridge may take to answer a request.
    /// </summary>
    /// <remarks>
    /// A bridge that does not answer in time counts as unreachable.
    /// </remarks>
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Gets or sets the roots the certificates of the bridges are signed with, <c>null</c> for the roots of Philips Hue and Signify.
    /// </summary>
    /// <remarks>
    /// Only the tests set it, a fake bridge cannot have a certificate signed by the real roots.
    /// </remarks>
    internal X509Certificate2Collection? TrustedRoots { get; set; }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override RGBDeviceProviderOptions Clone()
    {
        PhilipsHueDeviceProviderOptions clone = (PhilipsHueDeviceProviderOptions)base.Clone();
        clone.BridgeDefinitions = BridgeDefinitions == null ? null! : [.. BridgeDefinitions];
        return clone;
    }

    /// <inheritdoc />
    protected override void AddProblems(ICollection<OptionsProblem> problems)
    {
        base.AddProblems(problems);

        if ((RequestTimeout <= TimeSpan.Zero) && (RequestTimeout != Timeout.InfiniteTimeSpan)) problems.Add(new OptionsProblem(null, nameof(RequestTimeout), $"{nameof(RequestTimeout)} needs to be positive or infinite."));

        if (BridgeDefinitions == null)
        {
            problems.Add(new OptionsProblem(null, nameof(BridgeDefinitions), $"{nameof(BridgeDefinitions)} cannot be null."));
            return;
        }

        foreach (PhilipsHueBridgeDefinition definition in BridgeDefinitions)
        {
            if (definition == null)
                problems.Add(new OptionsProblem(null, nameof(BridgeDefinitions), $"{nameof(BridgeDefinitions)} cannot contain null."));
            else if (GetProblem(definition) is { } problem)
                problems.Add(problem);
        }
    }

    private static OptionsProblem? GetProblem(PhilipsHueBridgeDefinition definition)
    {
        if (!PhilipsHueAPI.TryGetBaseAddress(definition.Address, out _))
            return new OptionsProblem(definition, nameof(PhilipsHueBridgeDefinition.Address), $"'{definition.Address}' is not a host name or IPv4 address with an optional port.");
        if (string.IsNullOrWhiteSpace(definition.ApplicationKey))
            return new OptionsProblem(definition, nameof(PhilipsHueBridgeDefinition.ApplicationKey), $"The bridge '{definition.Address}' needs an application key.");
        if (!TryDecodeClientKey(definition.ClientKey, out _))
            return new OptionsProblem(definition, nameof(PhilipsHueBridgeDefinition.ClientKey), $"The client key of the bridge '{definition.Address}' needs to be hex digits.");
        if ((definition.EntertainmentConfiguration != null) && string.IsNullOrWhiteSpace(definition.EntertainmentConfiguration))
            return new OptionsProblem(definition, nameof(PhilipsHueBridgeDefinition.EntertainmentConfiguration), $"The entertainment configuration of the bridge '{definition.Address}' cannot be empty, use null for the only one.");
        return null;
    }

    /// <inheritdoc />
    protected override void RemoveDefinitions(IReadOnlySet<object> definitions) => BridgeDefinitions.RemoveAll(definitions.Contains);

    /// <summary>
    /// Decodes the specified client key.
    /// </summary>
    /// <param name="clientKey">The client key as hex digits.</param>
    /// <param name="key">The decoded key.</param>
    /// <returns><c>true</c> if the key is a non-empty sequence of hex digits; otherwise, <c>false</c>.</returns>
    internal static bool TryDecodeClientKey(string? clientKey, out byte[] key)
    {
        key = [];
        if (string.IsNullOrWhiteSpace(clientKey) || ((clientKey.Length % 2) != 0)) return false;

        try
        {
            key = Convert.FromHexString(clientKey);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    #endregion
}
