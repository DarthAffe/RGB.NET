using System;

namespace RGB.NET.Devices.PhilipsHue;

/// <inheritdoc />
/// <summary>
/// Represents the error a bridge answers a registration with if its link button is not pressed.
/// </summary>
public sealed class PhilipsHueLinkButtonException : InvalidOperationException
{
    #region Properties & Fields

    /// <summary>
    /// Gets the address of the bridge.
    /// </summary>
    public string Address { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="PhilipsHueLinkButtonException"/> class.
    /// </summary>
    /// <param name="address">The address of the bridge.</param>
    public PhilipsHueLinkButtonException(string address)
        : base($"The link button of the Philips Hue bridge at '{address}' is not pressed. Press it, then register within 30 seconds.")
    {
        this.Address = address;
    }

    #endregion
}
