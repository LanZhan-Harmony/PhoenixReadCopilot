namespace PhoenixReadCopilot.Updater.Models;

/// <summary>
/// GitHub 镜像加速代理节点信息.
/// </summary>
internal sealed class MirrorNode
{
    /// <summary>节点名称.</summary>
    internal string Name { get; init; } = string.Empty;

    /// <summary>节点代理 URL 前缀 (如 https://gh-proxy.com).</summary>
    internal string Url { get; init; } = string.Empty;

    /// <summary>测速延迟 (毫秒). -1 表示不可用.</summary>
    internal long Latency { get; set; } = -1;

    /// <summary>测速吞吐量 (字节/秒). 0 表示未测出.</summary>
    internal double BytesPerSecond { get; set; }

    /// <summary>节点是否支持 HTTP Range 分片下载 (返回 206 Partial Content).</summary>
    internal bool SupportsRange { get; set; }
}
