namespace PhoenixReadCopilot.Updater.Models;

/// <summary>
/// 一个可用的发行版，包含版本号和对应架构的下载资源.
/// </summary>
public sealed class AppRelease
{
    internal AppRelease(
        Version version,
        SourceAsset asset,
        bool isPrerelease = false,
        string releaseNotes = ""
    )
    {
        Version = version;
        Asset = asset;
        IsPrerelease = isPrerelease;
        ReleaseNotes = releaseNotes;
    }

    /// <summary>版本号 (如 0.1.0.0).</summary>
    public Version Version { get; }

    /// <summary>对应当前架构的下载资源.</summary>
    internal SourceAsset Asset { get; }

    /// <summary>是否为预发布版本.</summary>
    public bool IsPrerelease { get; }

    /// <summary>更新说明 (提取自“此版本的更改”).</summary>
    public string ReleaseNotes { get; }
}
