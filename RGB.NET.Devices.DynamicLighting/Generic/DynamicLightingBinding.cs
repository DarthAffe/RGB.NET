using System.Threading;

namespace RGB.NET.Devices.DynamicLighting;

/// <summary>
/// Represents the proxy device a device writes to.
/// </summary>
/// <remarks>
/// It outlives sessions and replugs. A rebound device writes to the new handle.
/// </remarks>
/// <param name="handle">The handle of the device in the current session of the proxy.</param>
internal sealed class DynamicLightingBinding(int handle)
{
    #region Properties & Fields

    private volatile int _handle = handle;
    /// <summary>
    /// Gets or sets the handle of the device in the current session of the proxy.
    /// </summary>
    public int Handle
    {
        get => _handle;
        set => _handle = value;
    }

    private volatile Target? _claim;
    /// <summary>
    /// Gets or sets the session and handle the colors are sent to.
    /// </summary>
    /// <remarks>
    /// <c>null</c> while the device is not claimed.
    /// </remarks>
    public Target? Claim
    {
        get => _claim;
        set => _claim = value;
    }

    /// <summary>
    /// Gets or sets the number of the newest claim.
    /// </summary>
    /// <remarks>
    /// A claim that is answered after a newer one started does not apply.
    /// Only used under the lock of the provider.
    /// </remarks>
    public int ClaimGeneration { get; set; }

    /// <summary>
    /// Gets or sets whether Windows shows the colors of the claimed device.
    /// </summary>
    /// <remarks>
    /// <c>null</c> if it is not known. Only used under the lock of the provider.
    /// </remarks>
    public bool? IsShown { get; set; }

    /// <summary>
    /// Gets or sets the timer that warns about a device that is not shown for a while.
    /// </summary>
    /// <remarks>
    /// Only used under the lock of the provider.
    /// </remarks>
    public ITimer? NotShownTimer { get; set; }

    #endregion

    #region Types

    /// <summary>
    /// Represents a claimed device.
    /// </summary>
    /// <param name="Client">The session that claimed it.</param>
    /// <param name="Handle">The handle of the device in the session.</param>
    public sealed record Target(ProxyClient Client, int Handle);

    #endregion
}
