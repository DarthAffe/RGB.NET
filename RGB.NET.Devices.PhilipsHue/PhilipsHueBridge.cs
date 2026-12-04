// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;

namespace RGB.NET.Devices.PhilipsHue;

/// <summary>
/// Contains the setup of a bridge, the keys and the entertainment configuration are needed in the <see cref="PhilipsHueBridgeDefinition"/>.
/// </summary>
/// <remarks>
/// To register an application press the link button of the bridge, then call <see cref="RegisterAsync"/> within 30 seconds.
/// The keys stay valid until the application is removed in the Hue app or the bridge is reset.
/// Entertainment configurations are created in the Hue app as entertainment areas.
/// </remarks>
public static class PhilipsHueBridge
{
    #region Constants

    private static readonly TimeSpan REQUEST_TIMEOUT = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The longest application name a bridge accepts.
    /// </summary>
    public const int MAX_APPLICATION_NAME_LENGTH = 20;

    /// <summary>
    /// The longest device name a bridge accepts.
    /// </summary>
    public const int MAX_DEVICE_NAME_LENGTH = 19;

    #endregion

    #region Methods

    /// <summary>
    /// Registers an application with the bridge at the specified address.
    /// </summary>
    /// <remarks>
    /// The application is shown as "{application name}#{device name}" in the Hue app.
    /// </remarks>
    /// <param name="address">The host name or IPv4 address of the bridge, optionally with the port of its API.</param>
    /// <param name="applicationName">The name of the application, up to 20 characters.</param>
    /// <param name="deviceName">The name of the device the application runs on, up to 19 characters.</param>
    /// <param name="cancellationToken">The token to cancel the request.</param>
    /// <returns>The application key and the client key.</returns>
    /// <exception cref="ArgumentException">The address is not a host name or IPv4 address with an optional port or a name is empty, too long or contains a '#'.</exception>
    /// <exception cref="PhilipsHueLinkButtonException">The link button of the bridge is not pressed.</exception>
    /// <exception cref="HttpRequestException">The bridge did not answer, its certificate is not trusted or it answered with another error.</exception>
    /// <exception cref="InvalidDataException">The answer contains no keys.</exception>
    public static Task<PhilipsHueCredentials> RegisterAsync(string address, string applicationName, string deviceName, CancellationToken cancellationToken = default)
        => RegisterWithRootsAsync(address, applicationName, deviceName, PhilipsHueCertificates.GetRoots(), cancellationToken);

    internal static async Task<PhilipsHueCredentials> RegisterWithRootsAsync(string address, string applicationName, string deviceName, X509Certificate2Collection roots, CancellationToken cancellationToken)
    {
        Uri baseAddress = GetBaseAddress(address);
        ValidateName(applicationName, MAX_APPLICATION_NAME_LENGTH, nameof(applicationName));
        ValidateName(deviceName, MAX_DEVICE_NAME_LENGTH, nameof(deviceName));

        using HttpClient client = PhilipsHueAPI.CreateClient(REQUEST_TIMEOUT, roots);
        return await PhilipsHueAPI.RegisterAsync(client, baseAddress, address, $"{applicationName}#{deviceName}", cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Gets the entertainment configurations of the bridge at the specified address.
    /// </summary>
    /// <param name="address">The host name or IPv4 address of the bridge, optionally with the port of its API.</param>
    /// <param name="applicationKey">The application key, see <see cref="RegisterAsync"/>.</param>
    /// <param name="cancellationToken">The token to cancel the request.</param>
    /// <returns>The configurations.</returns>
    /// <exception cref="ArgumentException">The address is not a host name or IPv4 address with an optional port or the key is empty.</exception>
    /// <exception cref="HttpRequestException">The bridge did not answer, its certificate is not trusted or it answered with an error.</exception>
    public static Task<IReadOnlyList<PhilipsHueEntertainmentConfiguration>> GetEntertainmentConfigurationsAsync(string address, string applicationKey, CancellationToken cancellationToken = default)
        => GetEntertainmentConfigurationsWithRootsAsync(address, applicationKey, PhilipsHueCertificates.GetRoots(), cancellationToken);

    internal static async Task<IReadOnlyList<PhilipsHueEntertainmentConfiguration>> GetEntertainmentConfigurationsWithRootsAsync(string address, string applicationKey, X509Certificate2Collection roots,
                                                                                                                                  CancellationToken cancellationToken)
    {
        Uri baseAddress = GetBaseAddress(address);
        ArgumentException.ThrowIfNullOrWhiteSpace(applicationKey);

        using HttpClient client = PhilipsHueAPI.CreateClient(REQUEST_TIMEOUT, roots);
        List<PhilipsHueEntertainmentConfigurationResource> configurations = await PhilipsHueAPI.GetEntertainmentConfigurationsAsync(client, baseAddress, applicationKey, cancellationToken)
                                                                                               .ConfigureAwait(false);

        return [.. configurations.Where(x => !string.IsNullOrWhiteSpace(x.Id))
                                 .Select(x => new PhilipsHueEntertainmentConfiguration(x.Id!, PhilipsHueDeviceDescriptor.GetName(x), x.Channels?.Count ?? 0))];
    }

    private static Uri GetBaseAddress(string address)
        => PhilipsHueAPI.TryGetBaseAddress(address, out Uri baseAddress) ? baseAddress : throw new ArgumentException($"'{address}' is not a host name or IPv4 address with an optional port.", nameof(address));

    private static void ValidateName(string name, int maxLength, string parameterName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name, parameterName);
        if (name.Length > maxLength) throw new ArgumentException($"The name can have up to {maxLength} characters.", parameterName);
        if (name.Contains('#')) throw new ArgumentException("The name cannot contain a '#'.", parameterName);
    }

    #endregion
}
