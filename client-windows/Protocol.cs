using System.Text.Json.Serialization;

namespace ConsentCameraOps.Client;

public sealed class ServerCommand
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "";

    [JsonPropertyName("session_id")]
    public string? SessionId { get; set; }

    [JsonPropertyName("message")]
    public string? Message { get; set; }
}

public sealed class ClientEvent
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "";

    [JsonPropertyName("session_id")]
    public string? SessionId { get; set; }

    [JsonPropertyName("message")]
    public string? Message { get; set; }
}
