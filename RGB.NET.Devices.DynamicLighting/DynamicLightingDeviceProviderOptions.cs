using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using RGB.NET.Core;

namespace RGB.NET.Devices.DynamicLighting;

/// <inheritdoc />
/// <summary>
/// Represents the options of the <see cref="DynamicLightingDeviceProvider"/>.
/// </summary>
public sealed class DynamicLightingDeviceProviderOptions : RGBDeviceProviderOptions
{
    #region Constants

    /// <summary>
    /// The name of the pipe of the RGB.NET Dynamic Lighting Proxy.
    /// </summary>
    public const string DEFAULT_PIPE_NAME = "RGB.NET.DynamicLightingProxy";

    internal const string DEFAULT_NAME = "DynamicLighting";

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets or sets the name of the provider.
    /// </summary>
    /// <remarks>
    /// It is the provider part of the ids of the devices.
    /// </remarks>
    public string Name { get; set; } = DEFAULT_NAME;

    /// <summary>
    /// Gets or sets the name of the pipe of the proxy, without "\\.\pipe\".
    /// </summary>
    public string PipeName { get; set; } = DEFAULT_PIPE_NAME;

    /// <summary>
    /// Gets or sets the name the provider is shown with in the proxy and to its other clients.
    /// </summary>
    /// <remarks>
    /// It defaults to "RGB.NET (&lt;app&gt;)" with the name of the entry assembly. That way the proxy can tell apps apart.
    /// The proxy shortens it to 64 characters.
    /// </remarks>
    public string ClientName { get; set; } = GetDefaultClientName();

    /// <summary>
    /// Gets or sets the time to wait while the proxy is busy accepting other clients.
    /// </summary>
    /// <remarks>
    /// A proxy that is not running fails the connect right away.
    /// </remarks>
    public TimeSpan ConnectTimeout { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Gets or sets the time the proxy may take to answer a request or to take the colors.
    /// </summary>
    /// <remarks>
    /// A proxy that does not answer in time is treated as lost.
    /// Claims have a timeout of their own, see <see cref="ClaimTimeout"/>.
    /// </remarks>
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Gets or sets the time the proxy may take to answer a claim.
    /// </summary>
    /// <remarks>
    /// A proxy that does not answer in time is treated as lost.
    /// Windows hands a claimed device over to the proxy first, which took more than 10 seconds on some devices.
    /// </remarks>
    public TimeSpan ClaimTimeout { get; set; } = TimeSpan.FromSeconds(30);

    #endregion

    #region Methods

    private static string GetDefaultClientName()
    {
        string? app = Assembly.GetEntryAssembly()?.GetName().Name ?? Path.GetFileNameWithoutExtension(Environment.ProcessPath);
        return string.IsNullOrWhiteSpace(app) ? "RGB.NET" : $"RGB.NET ({app})";
    }

    /// <inheritdoc />
    protected override void AddProblems(ICollection<OptionsProblem> problems)
    {
        base.AddProblems(problems);

        if (string.IsNullOrWhiteSpace(PipeName) || PipeName.Contains('\\')) problems.Add(new OptionsProblem(null, nameof(PipeName), $"{nameof(PipeName)} cannot be empty or contain '\\'."));
        if (string.IsNullOrWhiteSpace(ClientName)) problems.Add(new OptionsProblem(null, nameof(ClientName), $"{nameof(ClientName)} cannot be empty."));
        AddTimeoutProblem(problems, ConnectTimeout, nameof(ConnectTimeout));
        AddTimeoutProblem(problems, RequestTimeout, nameof(RequestTimeout));
        AddTimeoutProblem(problems, ClaimTimeout, nameof(ClaimTimeout));
    }

    private static void AddTimeoutProblem(ICollection<OptionsProblem> problems, TimeSpan timeout, string name)
    {
        if ((timeout <= TimeSpan.Zero) && (timeout != Timeout.InfiniteTimeSpan)) problems.Add(new OptionsProblem(null, name, $"{name} needs to be positive or infinite."));
    }

    #endregion
}
