using System.Text.Json.Serialization;

namespace PhoenixReadCopilot.Updater.Models;

internal sealed class MirrorApiResponse
{
    [JsonPropertyName("code")]
    public int Code { get; set; }

    [JsonPropertyName("data")]
    public List<MirrorApiNode>? Data { get; set; }
}
