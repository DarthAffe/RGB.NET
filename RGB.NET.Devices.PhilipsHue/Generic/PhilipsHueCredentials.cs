using System.Text;

namespace RGB.NET.Devices.PhilipsHue;

/// <summary>
/// Represents the keys an application gets when it is registered with a bridge, see <see cref="PhilipsHueBridge.RegisterAsync"/>.
/// </summary>
/// <remarks>
/// <see cref="object.ToString"/> does not show the keys, so they do not end up in logs.
/// </remarks>
/// <param name="ApplicationKey">The application key, it authorizes the requests to the API and identifies the application in the stream.</param>
/// <param name="ClientKey">The client key, 32 hex digits. It encrypts the stream.</param>
public sealed record PhilipsHueCredentials(string ApplicationKey, string ClientKey)
{
    #region Methods

    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"{nameof(ApplicationKey)} = ***, {nameof(ClientKey)} = ***");
        return true;
    }

    #endregion
}
