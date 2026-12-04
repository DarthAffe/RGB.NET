using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace RGB.NET.Devices.PhilipsHue;

/// <summary>
/// Represents the answer of the CLIP API version 2 of a bridge.
/// </summary>
/// <typeparam name="T">The type of the resources.</typeparam>
internal sealed class PhilipsHueResponse<T>
{
    /// <summary>
    /// Gets or sets the errors, empty if the request succeeded.
    /// </summary>
    [JsonPropertyName("errors")]
    public List<PhilipsHueError>? Errors { get; set; }

    /// <summary>
    /// Gets or sets the resources.
    /// </summary>
    [JsonPropertyName("data")]
    public List<T>? Data { get; set; }
}

/// <summary>
/// Represents an error in the answer of the CLIP API version 2.
/// </summary>
internal sealed class PhilipsHueError
{
    /// <summary>
    /// Gets or sets the description of the error.
    /// </summary>
    [JsonPropertyName("description")]
    public string? Description { get; set; }
}

/// <summary>
/// Represents the part of the bridge resource the provider uses.
/// </summary>
internal sealed class PhilipsHueBridgeResource
{
    /// <summary>
    /// Gets or sets the id of the resource.
    /// </summary>
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    /// <summary>
    /// Gets or sets the id of the bridge, like "001788fffe4a5b6c". It is the same as in the name of the certificate of the bridge.
    /// </summary>
    [JsonPropertyName("bridge_id")]
    public string? BridgeId { get; set; }
}

/// <summary>
/// Represents the part of an entertainment configuration resource the provider uses.
/// </summary>
internal sealed class PhilipsHueEntertainmentConfigurationResource
{
    /// <summary>
    /// Gets or sets the id of the configuration.
    /// </summary>
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    /// <summary>
    /// Gets or sets the metadata of the configuration.
    /// </summary>
    [JsonPropertyName("metadata")]
    public PhilipsHueMetadata? Metadata { get; set; }

    /// <summary>
    /// Gets or sets the name of the configuration, the bridge repeats the name of the metadata here.
    /// </summary>
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    /// <summary>
    /// Gets or sets the status of the configuration, "active" while an application streams to it, otherwise "inactive".
    /// </summary>
    [JsonPropertyName("status")]
    public string? Status { get; set; }

    /// <summary>
    /// Gets or sets the channels of the configuration.
    /// </summary>
    [JsonPropertyName("channels")]
    public List<PhilipsHueChannelResource>? Channels { get; set; }
}

/// <summary>
/// Represents the metadata of a resource.
/// </summary>
internal sealed class PhilipsHueMetadata
{
    /// <summary>
    /// Gets or sets the name set in the Hue app.
    /// </summary>
    [JsonPropertyName("name")]
    public string? Name { get; set; }
}

/// <summary>
/// Represents a channel of an entertainment configuration, a light or a segment of a gradient light.
/// </summary>
internal sealed class PhilipsHueChannelResource
{
    /// <summary>
    /// Gets or sets the id of the channel, it addresses the channel in the stream.
    /// </summary>
    [JsonPropertyName("channel_id")]
    public int ChannelId { get; set; }

    /// <summary>
    /// Gets or sets the position of the channel in the entertainment area.
    /// </summary>
    [JsonPropertyName("position")]
    public PhilipsHuePosition? Position { get; set; }
}

/// <summary>
/// Represents a position in an entertainment area, every axis goes from -1 to 1.
/// </summary>
internal sealed class PhilipsHuePosition
{
    /// <summary>
    /// Gets or sets the position from left (-1) to right (1).
    /// </summary>
    [JsonPropertyName("x")]
    public float X { get; set; }

    /// <summary>
    /// Gets or sets the position from the back (-1) to the front (1), the front is where the screen is.
    /// </summary>
    [JsonPropertyName("y")]
    public float Y { get; set; }

    /// <summary>
    /// Gets or sets the position from the floor (-1) to the ceiling (1).
    /// </summary>
    [JsonPropertyName("z")]
    public float Z { get; set; }
}

/// <summary>
/// Represents the reference to a resource a change is answered with.
/// </summary>
internal sealed class PhilipsHueResourceReference
{
    /// <summary>
    /// Gets or sets the id of the resource.
    /// </summary>
    [JsonPropertyName("rid")]
    public string? ResourceId { get; set; }
}

/// <summary>
/// Represents the request that starts or stops the streaming to an entertainment configuration.
/// </summary>
internal sealed class PhilipsHueActionRequest
{
    /// <summary>
    /// Gets or sets the action, "start" or "stop".
    /// </summary>
    [JsonPropertyName("action")]
    public string Action { get; set; } = "";
}

/// <summary>
/// Represents the request registering an application with a bridge.
/// </summary>
internal sealed class PhilipsHueRegistrationRequest
{
    /// <summary>
    /// Gets or sets the name the application is shown with in the Hue app, "{application name}#{device name}".
    /// </summary>
    [JsonPropertyName("devicetype")]
    public string DeviceType { get; set; } = "";

    /// <summary>
    /// Gets or sets a value indicating whether the bridge creates the client key needed for streaming.
    /// </summary>
    [JsonPropertyName("generateclientkey")]
    public bool GenerateClientKey { get; set; }
}

/// <summary>
/// Represents an entry in the answer to a registration.
/// </summary>
internal sealed class PhilipsHueRegistrationResult
{
    /// <summary>
    /// Gets or sets the keys of a successful registration.
    /// </summary>
    [JsonPropertyName("success")]
    public PhilipsHueRegistrationSuccess? Success { get; set; }

    /// <summary>
    /// Gets or sets the error of a failed registration.
    /// </summary>
    [JsonPropertyName("error")]
    public PhilipsHueRegistrationError? Error { get; set; }
}

/// <summary>
/// Represents the keys of a successful registration.
/// </summary>
internal sealed class PhilipsHueRegistrationSuccess
{
    /// <summary>
    /// Gets or sets the application key.
    /// </summary>
    [JsonPropertyName("username")]
    public string? UserName { get; set; }

    /// <summary>
    /// Gets or sets the client key, 32 hex digits.
    /// </summary>
    [JsonPropertyName("clientkey")]
    public string? ClientKey { get; set; }
}

/// <summary>
/// Represents the error of a failed registration.
/// </summary>
internal sealed class PhilipsHueRegistrationError
{
    /// <summary>
    /// The type of the error the bridge answers with while its link button is not pressed.
    /// </summary>
    internal const int LINK_BUTTON_NOT_PRESSED = 101;

    /// <summary>
    /// Gets or sets the type of the error.
    /// </summary>
    [JsonPropertyName("type")]
    public int Type { get; set; }

    /// <summary>
    /// Gets or sets the description of the error.
    /// </summary>
    [JsonPropertyName("description")]
    public string? Description { get; set; }
}

/// <summary>
/// Represents the source generated serializer of the bridge API.
/// </summary>
[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(PhilipsHueResponse<PhilipsHueBridgeResource>))]
[JsonSerializable(typeof(PhilipsHueResponse<PhilipsHueEntertainmentConfigurationResource>))]
[JsonSerializable(typeof(PhilipsHueResponse<PhilipsHueResourceReference>))]
[JsonSerializable(typeof(PhilipsHueActionRequest))]
[JsonSerializable(typeof(PhilipsHueRegistrationRequest))]
[JsonSerializable(typeof(List<PhilipsHueRegistrationResult>))]
internal sealed partial class PhilipsHueJsonContext : JsonSerializerContext;
