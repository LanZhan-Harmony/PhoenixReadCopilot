using System.Net;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text.Json;
using PhoenixReadCopilot.Updater.Enums;
using PhoenixReadCopilot.Updater.Models;

namespace PhoenixReadCopilot.Updater;

/// <summary>
/// PhoenixReadCopilot 的 GitHub Release 更新检查器.
/// <para>
/// 资源文件命名约定: <c>PhoenixReadCopilot_{version}_{arch}.zip</c>
/// (如 <c>PhoenixReadCopilot_0.1.0.0_x64.zip</c>).
/// </para>
/// <para>
/// 同时获取 Release 和 Pre-Release，取版本最新的一个.
/// 获取 Release 列表时支持官方 API、镜像代理以及 GitHub520 Hosts 三级回退；
/// 下载时通过 <see cref="GitHubMirrorService"/> 自动选择最快的 GitHub 镜像加速节点.
/// </para>
/// </summary>
public sealed class GitHubUpdater
{
    private const string Owner = "LanZhan-Harmony";
    private const string Repo = "PhoenixReadCopilot";
    private const string AppName = "PhoenixReadCopilot";

    private readonly HttpClient _http;
    private readonly GitHubMirrorService _mirrorService;
    private readonly string _architecture;
    private readonly TextWriter _log;

    /// <param name="http">可选的预配置 <see cref="HttpClient"/>.</param>
    /// <param name="log">日志输出.</param>
    public GitHubUpdater(HttpClient? http = null, TextWriter? log = null)
    {
        _http = http ?? CreateDefaultHttpClient();
        _log = log ?? Console.Out;
        _mirrorService = new GitHubMirrorService(_http, _log);
        _architecture = GetCurrentArchitecture();
    }

    /// <summary>
    /// 检查是否有新版本可用（返回详细状态，区分“已是最新”和“检查失败”）.
    /// </summary>
    public async Task<UpdateCheckResult> CheckForUpdateDetailedAsync(
        Version currentVersion,
        CancellationToken ct = default
    )
    {
        await _log.WriteLineAsync(
            $"检查更新 (当前版本 {currentVersion}, 架构 {_architecture})...",
            ct
        );

        (List<GitHubRelease>? releases, string? error) = await FetchReleasesAsync(ct)
            .ConfigureAwait(false);
        if (releases is null)
        {
            await _log.WriteLineAsync($"无法获取版本信息: {error}", ct);
            return new UpdateCheckResult(UpdateCheckStatus.Failed, ErrorMessage: error);
        }

        if (releases.Count == 0)
        {
            await _log.WriteLineAsync("仓库暂无任何发布版本.", ct);
            return new UpdateCheckResult(UpdateCheckStatus.UpToDate);
        }

        AppRelease? newest = FindNewestRelease(releases);
        if (newest is null)
        {
            await _log.WriteLineAsync($"未找到适用于 {_architecture} 架构的版本.", ct);
            return new UpdateCheckResult(UpdateCheckStatus.UpToDate);
        }

        if (newest.Version <= currentVersion)
        {
            await _log.WriteLineAsync($"已是最新版本 (远程最新 {newest.Version}).", ct);
            return new UpdateCheckResult(UpdateCheckStatus.UpToDate);
        }

        await _log.WriteLineAsync(
            $"发现新版本: {newest.Version} (当前 {currentVersion}){(newest.IsPrerelease ? " [预发布]" : "")}.",
            ct
        );
        return new UpdateCheckResult(UpdateCheckStatus.UpdateAvailable, newest);
    }

    /// <summary>
    /// 下载指定版本的更新包到目标路径.
    /// 自动通过镜像加速服务选择最快节点下载.
    /// </summary>
    /// <param name="release">要下载的发行版.</param>
    /// <param name="destPath">下载保存的本地路径.</param>
    /// <param name="progress">下载进度回调.</param>
    /// <param name="ct">取消令牌.</param>
    /// <returns>下载是否成功.</returns>
    internal async Task<bool> DownloadUpdateAsync(
        AppRelease release,
        string destPath,
        IProgress<(long Downloaded, long Total)>? progress = null,
        CancellationToken ct = default
    )
    {
        await _log.WriteLineAsync($"开始下载更新 {release.Version}...", ct);
        return await _mirrorService
            .DownloadWithFastestMirrorAsync(release.Asset.DownloadUrl, destPath, progress, ct)
            .ConfigureAwait(false);
    }

    private async Task<(List<GitHubRelease>? Releases, string? Error)> FetchReleasesAsync(
        CancellationToken ct
    )
    {
        const string apiUrl = $"https://api.github.com/repos/{Owner}/{Repo}/releases";

        // 1. 优先尝试直接访问 GitHub API
        (List<GitHubRelease>? direct, string? lastError) = await TryFetchReleasesFromUrlAsync(
                _http,
                apiUrl,
                TimeSpan.FromSeconds(6),
                ct
            )
            .ConfigureAwait(false);
        if (direct is not null)
        {
            return (direct, null);
        }

        // 2. 直连失败，尝试通过镜像节点代理 GitHub API
        await _log.WriteLineAsync("直连 GitHub API 失败，尝试通过镜像节点获取...", ct);
        foreach (string mirror in GitHubMirrorService.FallbackMirrors)
        {
            string mirrorApiUrl = $"{mirror.TrimEnd('/')}/{apiUrl}";
            (List<GitHubRelease>? mirrored, string? mirrorErr) = await TryFetchReleasesFromUrlAsync(
                    _http,
                    mirrorApiUrl,
                    TimeSpan.FromSeconds(6),
                    ct
                )
                .ConfigureAwait(false);
            if (mirrored is not null)
            {
                await _log.WriteLineAsync($"已通过镜像 {mirror} 成功获取 Release 列表.", ct);
                return (mirrored, null);
            }

            if (mirrorErr is not null)
            {
                lastError = mirrorErr;
            }
        }

        // 3. 镜像也失败，尝试通过 GitHub520 hosts 绕过 DNS 污染直连
        await _log.WriteLineAsync("镜像获取 Release 失败，尝试通过 GitHub520 hosts 直连...", ct);
        Dictionary<string, IPAddress> hostsMap = await GitHubHostsResolver
            .FetchHostsMapAsync(_http, _log, ct)
            .ConfigureAwait(false);
        if (hostsMap.Count > 0)
        {
            using HttpClient hostsHttp = GitHubHostsResolver.CreateHttpClientWithHosts(hostsMap);
            (List<GitHubRelease>? viaHosts, string? hostsErr) = await TryFetchReleasesFromUrlAsync(
                    hostsHttp,
                    apiUrl,
                    TimeSpan.FromSeconds(8),
                    ct
                )
                .ConfigureAwait(false);
            if (viaHosts is not null)
            {
                await _log.WriteLineAsync("已通过 GitHub520 hosts 成功获取 Release 列表.", ct);
                return (viaHosts, null);
            }

            if (hostsErr is not null)
            {
                lastError = hostsErr;
            }
        }

        return (null, lastError ?? "无法连接到 GitHub API");
    }

    private async Task<(List<GitHubRelease>? Releases, string? Error)> TryFetchReleasesFromUrlAsync(
        HttpClient client,
        string url,
        TimeSpan timeout,
        CancellationToken ct
    )
    {
        using HttpRequestMessage req = new(HttpMethod.Get, url);
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        req.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        req.Headers.UserAgent.Add(new ProductInfoHeaderValue("PhoenixReadCopilot", "1.0"));

        using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);

        try
        {
            using HttpResponseMessage resp = await client
                .SendAsync(req, cts.Token)
                .ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                string msg = $"HTTP {(int)resp.StatusCode} ({resp.StatusCode})";
                await _log.WriteLineAsync($"请求 {url} 返回 {msg}.", cts.Token);
                return (null, msg);
            }

            string json = await resp.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
            List<GitHubRelease>? parsed = JsonSerializer.Deserialize(
                json,
                UpdaterJsonContext.Default.ListGitHubRelease
            );
            return (parsed ?? [], null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            await _log.WriteLineAsync($"请求 {url} 失败: {ex.Message}", cts.Token);
            return (null, ex.Message);
        }
    }

    /// <summary>
    /// 从所有 release 中找到版本号最大的、且有匹配当前架构资源的 release.
    /// </summary>
    private AppRelease? FindNewestRelease(List<GitHubRelease> releases)
    {
        AppRelease? best = null;

        foreach (GitHubRelease release in releases)
        {
            if (release.Draft)
            {
                continue;
            }

            // 从 tag_name 解析版本号
            // tag 格式: Pre-Release-0.1.0.0 或 Release-0.1.0.0 或 v0.1.0.0 或 0.1.0.0
            Version? version = ParseVersionFromTag(release.TagName);
            if (version is null)
            {
                continue;
            }

            // 查找匹配当前架构的 zip 资源
            SourceAsset? matchingAsset = FindMatchingAsset(release, version);
            if (matchingAsset is null)
            {
                continue;
            }

            string notes = ExtractChangelogSection(release.Body);
            AppRelease candidate = new(version, matchingAsset, release.Prerelease, notes);
            if (
                best is null
                || candidate.Version > best.Version
                || (
                    candidate.Version == best.Version
                    && !candidate.IsPrerelease
                    && best.IsPrerelease
                )
            )
            {
                best = candidate;
            }
        }

        return best;
    }

    /// <summary>
    /// 从 GitHub Release body 中提取“此版本的更改”小节的内容，
    /// 保留原有换行，去掉“此版本的更改”标题行以及其它小节（如“我应该下载哪个安装包？”）.
    /// </summary>
    private static string ExtractChangelogSection(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return string.Empty;
        }

        string normalized = body.Replace("\r\n", "\n").Replace('\r', '\n');
        string[] lines = normalized.Split('\n');

        int startIndex = -1;
        for (int i = 0; i < lines.Length; i++)
        {
            string trimmed = lines[i].Trim();
            string withoutHashes = trimmed.TrimStart('#').Trim();
            if (withoutHashes.Equals("此版本的更改", StringComparison.OrdinalIgnoreCase))
            {
                startIndex = i + 1;
                break;
            }
        }

        if (startIndex < 0)
        {
            return normalized.Trim();
        }

        List<string> sectionLines = [];
        for (int i = startIndex; i < lines.Length; i++)
        {
            string trimmed = lines[i].Trim();
            if (trimmed.StartsWith('#'))
            {
                break;
            }

            sectionLines.Add(lines[i].TrimEnd());
        }

        // 去除首尾空行，保留中间的原始换行
        while (sectionLines.Count > 0 && string.IsNullOrWhiteSpace(sectionLines[0]))
        {
            sectionLines.RemoveAt(0);
        }

        while (sectionLines.Count > 0 && string.IsNullOrWhiteSpace(sectionLines[^1]))
        {
            sectionLines.RemoveAt(sectionLines.Count - 1);
        }

        return string.Join(Environment.NewLine, sectionLines);
    }

    /// <summary>
    /// 从 release 的资源中查找匹配当前架构的 zip 文件.
    /// 资源命名: PhoenixReadCopilot_{version}_{arch}.zip
    /// </summary>
    private SourceAsset? FindMatchingAsset(GitHubRelease release, Version version)
    {
        // 期望的资源文件名
        string expectedName = $"{AppName}_{version}_{_architecture}.zip";

        foreach (GitHubAsset asset in release.Assets)
        {
            if (asset.Name.Equals(expectedName, StringComparison.OrdinalIgnoreCase))
            {
                return new SourceAsset(
                    asset.Name,
                    asset.BrowserDownloadUrl,
                    release.TagName,
                    asset.Size,
                    release.Prerelease
                );
            }
        }

        return null;
    }

    /// <summary>
    /// 从 tag name 中解析版本号.
    /// 支持格式: Pre-Release-0.1.0.0, Release-0.1.0.0, v0.1.0.0, 0.1.0.0
    /// </summary>
    private static Version? ParseVersionFromTag(string tagName)
    {
        if (string.IsNullOrWhiteSpace(tagName))
        {
            return null;
        }

        ReadOnlySpan<char> tag = tagName.AsSpan().Trim();

        // 移除常见前缀
        ReadOnlySpan<char> preReleasePrefix = "Pre-Release-";
        ReadOnlySpan<char> releasePrefix = "Release-";
        ReadOnlySpan<char> vPrefix = "v";

        if (tag.StartsWith(preReleasePrefix, StringComparison.OrdinalIgnoreCase))
        {
            tag = tag[preReleasePrefix.Length..];
        }
        else if (tag.StartsWith(releasePrefix, StringComparison.OrdinalIgnoreCase))
        {
            tag = tag[releasePrefix.Length..];
        }
        else if (tag.StartsWith(vPrefix, StringComparison.OrdinalIgnoreCase) && tag.Length > 1)
        {
            tag = tag[vPrefix.Length..];
        }

        return Version.TryParse(tag, out Version? version) ? version : null;
    }

    /// <summary>
    /// 获取当前进程的架构标识 (x64, x86, ARM64).
    /// </summary>
    private static string GetCurrentArchitecture()
    {
        return RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X64 => "x64",
            Architecture.X86 => "x86",
            Architecture.Arm64 => "arm64",
            _ => "x64",
        };
    }

    private static HttpClient CreateDefaultHttpClient()
    {
        HttpClient http = new();
        http.DefaultRequestHeaders.UserAgent.Add(
            new ProductInfoHeaderValue("PhoenixReadCopilot", "1.0")
        );
        return http;
    }
}
