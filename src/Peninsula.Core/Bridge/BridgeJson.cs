using System.Text.Json;
using System.Text.Json.Serialization;

namespace Peninsula.Core.Bridge;

/// <summary>The one set of JSON options used on both sides of the bridge and for settings files.</summary>
public static class BridgeJson
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,
    };
}
