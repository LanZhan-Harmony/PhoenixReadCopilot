using System.Text.Json.Serialization;

namespace PhoenixReadCopilot.Updater.Models;

internal sealed class MirrorApiNode
{
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("url")]
    public string Url { get; set; } = string.Empty;
}
