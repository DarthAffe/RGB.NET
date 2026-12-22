using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace RGB.NET.Devices.Nanoleaf;

/// <summary>
/// Represents what a Nanoleaf-device showed before the external control started or an application picked instead of it.
/// </summary>
/// <param name="IsOn">A value indicating whether the device was on.</param>
/// <param name="Effect">The name of the selected effect.</param>
/// <param name="ColorMode">What the device showed: "effect", "hs" for the hue and saturation or "ct" for the color temperature.</param>
/// <param name="Hue">The hue from 0 to 360.</param>
/// <param name="Saturation">The saturation from 0 to 100.</param>
/// <param name="ColorTemperature">The color temperature in kelvin.</param>
internal sealed record NanoleafPreviousState(bool IsOn, string Effect, string ColorMode, int Hue, int Saturation, int ColorTemperature)
{
    #region Constants

    internal const string COLOR_MODE_HUE = "hs";
    internal const string COLOR_MODE_TEMPERATURE = "ct";

    private const string EFFECT_COLOR = "*Solid*";

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets a value indicating whether the device shows an effect or color picked by the user instead of the external control.
    /// </summary>
    /// <remarks>
    /// Unsaved effects are not recognized, they are named "*Dynamic*" like the external control of Light Panels. A device that is off is left alone.
    /// </remarks>
    internal bool IsPicked => IsOn && (IsSelectable(Effect) || (Effect == EFFECT_COLOR));

    #endregion

    #region Methods

    /// <summary>
    /// Gets what the device shows from the specified info.
    /// </summary>
    /// <param name="info">The info reported by the device.</param>
    /// <returns>The state.</returns>
    internal static NanoleafPreviousState From(NanoleafInfo info)
    {
        NanoleafState state = info.State ?? new NanoleafState();
        return new NanoleafPreviousState(state.On?.Value ?? true, info.Effects?.Select ?? "", state.ColorMode ?? "",
                                         state.Hue?.Value ?? 0, state.Saturation?.Value ?? 0, state.ColorTemperature?.Value ?? 0);
    }

    /// <summary>
    /// Lets the device show this state again.
    /// </summary>
    /// <remarks>
    /// Effects with reserved names, like an unsaved one shown from the app, cannot be selected. The device keeps the last colors of the stream then.
    /// </remarks>
    /// <param name="client">The client sending the requests.</param>
    /// <param name="apiAddress">The address of the API of the device with its auth token.</param>
    /// <param name="cancellationToken">The token to cancel the requests.</param>
    /// <returns>A task that completes when the device shows the state.</returns>
    /// <exception cref="HttpRequestException">The device did not answer or answered with an error.</exception>
    internal async Task RestoreAsync(HttpClient client, Uri apiAddress, CancellationToken cancellationToken)
    {
        if (IsSelectable(Effect))
            await NanoleafAPI.SelectEffectAsync(client, apiAddress, Effect, cancellationToken).ConfigureAwait(false);
        else if (ColorMode == COLOR_MODE_TEMPERATURE)
            await NanoleafAPI.SetColorTemperatureAsync(client, apiAddress, ColorTemperature, cancellationToken).ConfigureAwait(false);
        else if (ColorMode == COLOR_MODE_HUE)
            await NanoleafAPI.SetHueAsync(client, apiAddress, Hue, Saturation, cancellationToken).ConfigureAwait(false);

        // Last, so selecting the effect does not switch it on again
        if (!IsOn)
            await NanoleafAPI.SetPowerAsync(client, apiAddress, false, cancellationToken).ConfigureAwait(false);
    }

    // Names in asterisks are reserved, like "*Solid*" for a single color or "*Dynamic*" for an effect that is not saved
    private static bool IsSelectable(string effect)
        => !string.IsNullOrWhiteSpace(effect) && !((effect.Length >= 2) && effect.StartsWith('*') && effect.EndsWith('*'));

    #endregion
}
