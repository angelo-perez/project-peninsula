using System.Text.Json;
using System.Text.Json.Serialization;

namespace Peninsula.Core.Bridge;

/// <summary>
/// Wire format shared by the native host and the TypeScript UI (see ui/src/bridge.ts).
/// Every message is a single JSON object; the <see cref="Kind"/> decides how it is handled.
/// </summary>
public sealed record BridgeMessage
{
    /// <summary>Correlates a response with its request. Absent on events.</summary>
    [JsonPropertyName("id")]
    public string? Id { get; init; }

    /// <summary>"request" (UI to host), "response" (host to UI) or "event" (host to UI, unsolicited).</summary>
    [JsonPropertyName("kind")]
    public required string Kind { get; init; }

    /// <summary>Dotted channel name such as "settings.get" or "host.fullscreenChanged".</summary>
    [JsonPropertyName("channel")]
    public required string Channel { get; init; }

    [JsonPropertyName("payload")]
    public JsonElement? Payload { get; init; }

    /// <summary>Set on failed responses only.</summary>
    [JsonPropertyName("error")]
    public string? Error { get; init; }

    public const string KindRequest = "request";
    public const string KindResponse = "response";
    public const string KindEvent = "event";
}
