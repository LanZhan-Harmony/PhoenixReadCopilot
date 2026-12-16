using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Logging;
using PhoenixReadCopilot.Updater.Models;

namespace PhoenixReadCopilot.Updater;

/// <summary>
/// GitHub 镜像加速服务，通过并发测速选择可用且下载速度最快的节点下载更新包.
/// </summary>
internal sealed class GitHubMirrorService(HttpClient http)
{
    private const string OfficialGitHub = "https://github.com";
    private const int ProbeBytesCount = 131_072; // 128 KB
    private const int EarlyExitHealthyCount = 3;
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ReadStallTimeout = TimeSpan.FromSeconds(15);

    /// <summary>内置的镜像节点列表.</summary>
    internal static readonly string[] FallbackMirrors =
    [
        "https://gh-proxy.com",
        "https://github.tbap.top",
        "https://ghproxy.icu",
        "https://ghfast.top",
        "https://github.chenc.dev",
        "https://ghproxy.net",
        "https://cdn.gh-proxy.com",
        "https://gh.inkchills.cn",
        "https://gh.sixyin.com",
        "https://gh.monlor.com",
    ];

    private readonly HttpClient _http = http;

    /// <summary>
    /// 选择最快的可用镜像节点，并通过该镜像下载文件.
    /// </summary>
    /// <param name="originalDownloadUrl">原始 GitHub 下载 URL.</param>
    /// <param name="destPath">下载保存的本地路径.</param>
    /// <param name="expectedSize">期望的文件大小（字节），小于等于 0 表示未知.</param>
    /// <param name="progress">下载进度回调 (已下载字节数, 总字节数).</param>
    /// <param name="ct">取消令牌.</param>
    /// <returns>下载是否成功.</returns>
    internal async Task<bool> DownloadWithFastestMirrorAsync(
        string originalDownloadUrl,
        string destPath,
        long expectedSize = -1,
        IProgress<(long Downloaded, long Total)>? progress = null,
        CancellationToken ct = default
    )
    {
        List<MirrorNode> nodes = GetMirrorNodes();

        // 并发测速（Range 128KB 探测实际吞吐量与可用性，最多等待 5 秒）
        nodes = await SpeedTestAsync(nodes, originalDownloadUrl, ct).ConfigureAwait(false);

        List<MirrorNode> candidates = [.. nodes.Where(n => n.Latency >= 0)];
        if (candidates.Count == 0)
        {
            Logger.Log("所有节点测速均未通过，按默认顺序依次尝试下载.", LogLevel.Warning);
            candidates = nodes;
        }

        // 尝试从最快的节点下载，失败则 fallback 到下一个
        foreach (MirrorNode node in candidates)
        {
            ct.ThrowIfCancellationRequested();
            string downloadUrl = BuildMirrorDownloadUrl(node.Url, originalDownloadUrl);

            try
            {
                await DownloadFileAsync(_http, downloadUrl, destPath, expectedSize, progress, ct)
                    .ConfigureAwait(false);
                return true;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                TryDeleteFile(destPath);
                throw;
            }
            catch (Exception ex)
            {
                TryDeleteFile(destPath);
                Logger.Log(
                    $"从 {node.Name} 下载失败: {ex.Message}，尝试下一个节点...",
                    LogLevel.Warning
                );
            }
        }

        // 兜底：尝试通过 GitHub520 hosts 绕过 DNS 污染直连下载
        try
        {
            Dictionary<string, IPAddress> hostsMap = await GitHubHostsResolver
                .FetchHostsMapAsync(_http, ct)
                .ConfigureAwait(false);
            if (hostsMap.Count > 0)
            {
                using HttpClient hostsHttp = GitHubHostsResolver.CreateHttpClientWithHosts(
                    hostsMap
                );
                await DownloadFileAsync(
                        hostsHttp,
                        originalDownloadUrl,
                        destPath,
                        expectedSize,
                        progress,
                        ct
                    )
                    .ConfigureAwait(false);
                return true;
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            TryDeleteFile(destPath);
            throw;
        }
        catch (Exception ex)
        {
            TryDeleteFile(destPath);
            Logger.Log($"通过 Hosts 直连下载失败: {ex.Message}", LogLevel.Warning);
        }

        Logger.Log("所有镜像节点均下载失败.", LogLevel.Error);
        return false;
    }

    private static List<MirrorNode> GetMirrorNodes()
    {
        List<MirrorNode> nodes = [new() { Name = "GitHub (官方)", Url = OfficialGitHub }];

        foreach (string url in FallbackMirrors)
        {
            nodes.Add(new MirrorNode { Name = new Uri(url).Host, Url = url });
        }

        return nodes;
    }

    /// <summary>
    /// 对所有节点并发进行轻量测速（最多等待 <see cref="ProbeTimeout"/>，达到足够可用节点后提前结束），
    /// 返回按吞吐量降序排列的节点列表（不可用的排在最后）.
    /// </summary>
    private async Task<List<MirrorNode>> SpeedTestAsync(
        List<MirrorNode> nodes,
        string testUrl,
        CancellationToken ct = default
    )
    {
        using CancellationTokenSource probeCts = CancellationTokenSource.CreateLinkedTokenSource(
            ct
        );
        probeCts.CancelAfter(ProbeTimeout);

        int healthyCount = 0;
        TaskCompletionSource allOrEnoughDone = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        Task[] tasks = new Task[nodes.Count];
        for (int i = 0; i < nodes.Count; i++)
        {
            MirrorNode node = nodes[i];
            tasks[i] = Task.Run(
                async () =>
                {
                    await TestNodeSpeedAsync(node, testUrl, probeCts.Token).ConfigureAwait(false);
                    if (
                        node.Latency >= 0
                        && Interlocked.Increment(ref healthyCount) >= EarlyExitHealthyCount
                    )
                    {
                        allOrEnoughDone.TrySetResult();
                    }
                },
                ct
            );
        }

        Task allTasks = Task.WhenAll(tasks);
        await Task.WhenAny(allTasks, allOrEnoughDone.Task).ConfigureAwait(false);

        // 若已凑够可用节点，取消剩余仍在卡顿的探测请求，避免继续等待死节点
        if (!allTasks.IsCompleted)
        {
            await probeCts.CancelAsync().ConfigureAwait(false);
            try
            {
                await allTasks.ConfigureAwait(false);
            }
            catch
            {
                // 探测任务内部已捕获异常
            }
        }

        nodes.Sort(
            (a, b) =>
            {
                if (a.Latency < 0 && b.Latency < 0)
                {
                    return 0;
                }

                if (a.Latency < 0)
                {
                    return 1;
                }

                if (b.Latency < 0)
                {
                    return -1;
                }

                // 优先按实际下载吞吐量降序排列
                int speedCmp = b.BytesPerSecond.CompareTo(a.BytesPerSecond);
                return speedCmp != 0 ? speedCmp : a.Latency.CompareTo(b.Latency);
            }
        );

        return nodes;
    }

    private static string BuildMirrorDownloadUrl(string mirrorBaseUrl, string originalUrl)
    {
        if (
            mirrorBaseUrl.Equals(OfficialGitHub, StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrEmpty(mirrorBaseUrl)
        )
        {
            return originalUrl;
        }

        string trimmed = mirrorBaseUrl.TrimEnd('/');
        return $"{trimmed}/{originalUrl}";
    }

    private async Task TestNodeSpeedAsync(MirrorNode node, string testUrl, CancellationToken ct)
    {
        string url = BuildMirrorDownloadUrl(node.Url, testUrl);
        Stopwatch sw = Stopwatch.StartNew();
        try
        {
            using HttpRequestMessage req = new(HttpMethod.Get, url);
            req.Headers.UserAgent.Add(new ProductInfoHeaderValue("PhoenixReadCopilot", "1.0"));
            req.Headers.Range = new RangeHeaderValue(0, ProbeBytesCount - 1);

            using HttpResponseMessage resp = await _http
                .SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct)
                .ConfigureAwait(false);

            if (!resp.IsSuccessStatusCode || IsTextResponse(resp))
            {
                node.Latency = -1;
                return;
            }

            await using Stream stream = await resp
                .Content.ReadAsStreamAsync(ct)
                .ConfigureAwait(false);

            byte[] buffer = new byte[16384];
            int totalRead = 0;
            byte[] headerBytes = new byte[2];
            int headerCollected = 0;

            while (totalRead < ProbeBytesCount)
            {
                int read = await stream
                    .ReadAsync(
                        buffer.AsMemory(0, Math.Min(buffer.Length, ProbeBytesCount - totalRead)),
                        ct
                    )
                    .ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                if (headerCollected < 2)
                {
                    int copyCount = Math.Min(2 - headerCollected, read);
                    Array.Copy(buffer, 0, headerBytes, headerCollected, copyCount);
                    headerCollected += copyCount;
                    if (
                        headerCollected == 2
                        && (headerBytes[0] != (byte)'P' || headerBytes[1] != (byte)'K')
                    )
                    {
                        node.Latency = -1;
                        return;
                    }
                }

                totalRead += read;
            }

            sw.Stop();

            if (totalRead < 2)
            {
                node.Latency = -1;
                return;
            }

            double elapsedSeconds = Math.Max(sw.Elapsed.TotalSeconds, 0.001);
            node.Latency = sw.ElapsedMilliseconds;
            node.BytesPerSecond = totalRead / elapsedSeconds;
        }
        catch
        {
            node.Latency = -1;
            node.BytesPerSecond = 0;
        }
    }

    private static async Task DownloadFileAsync(
        HttpClient client,
        string url,
        string destPath,
        long expectedSize,
        IProgress<(long Downloaded, long Total)>? progress,
        CancellationToken ct
    )
    {
        using HttpRequestMessage req = new(HttpMethod.Get, url);
        req.Headers.UserAgent.Add(new ProductInfoHeaderValue("PhoenixReadCopilot", "1.0"));

        using HttpResponseMessage resp = await client
            .SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct)
            .ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();

        if (IsTextResponse(resp))
        {
            throw new InvalidDataException("服务器返回了网页或文本错误响应，而非更新包。");
        }

        long contentLength = resp.Content.Headers.ContentLength ?? -1;
        long totalBytes = contentLength > 0 ? contentLength : expectedSize;

        await using Stream srcStream = await resp
            .Content.ReadAsStreamAsync(ct)
            .ConfigureAwait(false);
        await using FileStream destStream = new(
            destPath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 81920,
            useAsync: true
        );

        byte[] buffer = new byte[81920];
        long totalRead = 0;
        byte[] headerBytes = new byte[2];
        int headerCollected = 0;

        while (true)
        {
            using CancellationTokenSource stallCts =
                CancellationTokenSource.CreateLinkedTokenSource(ct);
            stallCts.CancelAfter(ReadStallTimeout);

            int bytesRead;
            try
            {
                bytesRead = await srcStream.ReadAsync(buffer, stallCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new TimeoutException("下载数据超时（连接无响应）。");
            }

            if (bytesRead <= 0)
            {
                break;
            }

            if (headerCollected < 2)
            {
                int copyCount = Math.Min(2 - headerCollected, bytesRead);
                Array.Copy(buffer, 0, headerBytes, headerCollected, copyCount);
                headerCollected += copyCount;
                if (
                    headerCollected == 2
                    && (headerBytes[0] != (byte)'P' || headerBytes[1] != (byte)'K')
                )
                {
                    throw new InvalidDataException("下载的文件不是有效的 ZIP 压缩包。");
                }
            }

            await destStream.WriteAsync(buffer.AsMemory(0, bytesRead), ct).ConfigureAwait(false);
            totalRead += bytesRead;
            progress?.Report((totalRead, totalBytes));
        }

        if (totalRead < 2)
        {
            throw new InvalidDataException("下载到的更新包为空。");
        }

        long requiredSize = expectedSize > 0 ? expectedSize : contentLength;
        if (requiredSize > 0 && totalRead != requiredSize)
        {
            throw new IOException(
                $"更新包下载不完整（已下载 {totalRead} / 期望 {requiredSize} 字节）。"
            );
        }
    }

    private static bool IsTextResponse(HttpResponseMessage resp)
    {
        string? mediaType = resp.Content.Headers.ContentType?.MediaType;
        return !string.IsNullOrEmpty(mediaType)
            && (
                mediaType.StartsWith("text/", StringComparison.OrdinalIgnoreCase)
                || mediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase)
                || mediaType.Equals("application/xhtml+xml", StringComparison.OrdinalIgnoreCase)
            );
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch { }
    }
}
