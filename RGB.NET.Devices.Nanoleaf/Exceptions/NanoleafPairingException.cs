using System;

namespace RGB.NET.Devices.Nanoleaf;

/// <inheritdoc />
/// <summary>
/// Represents the error a Nanoleaf-device answers a request for an auth token with if it is not in pairing mode.
/// </summary>
public sealed class NanoleafPairingException : InvalidOperationException
{
    #region Properties & Fields

    /// <summary>
    /// Gets the address of the device.
    /// </summary>
    public string Address { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="NanoleafPairingException"/> class.
    /// </summary>
    /// <param name="address">The address of the device.</param>
    public NanoleafPairingException(string address)
        : base($"The Nanoleaf device at '{address}' is not in pairing mode. Hold its power button for 5 to 7 seconds until the LEDs flash, then request the token within 30 seconds.")
    {
        this.Address = address;
    }

    #endregion
}
