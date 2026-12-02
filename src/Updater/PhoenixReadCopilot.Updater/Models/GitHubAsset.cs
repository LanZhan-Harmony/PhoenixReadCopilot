using System.Text.Json.Serialization;

namespace PhoenixReadCopilot.Updater.Models;

/// <summary>
/// GitHub Release API 返回的资源文件信息.
/// </summary>
internal sealed class GitHubAsset
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("browser_download_url")]
    public string BrowserDownloadUrl { get; set; } = string.Empty;

    [JsonPropertyName("size")]
    public long Size { get; set; }
}
