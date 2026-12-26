using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using PhoenixReadCopilot.Updater.Models;

namespace PhoenixReadCopilot.Updater;

/// <summary>
/// GitHub 镜像加速服务，优先从 github.akams.cn 动态获取节点（失败回退至内置列表），
/// 并按批并发测速选择可用且下载速度最快的节点下载更新包.
/// </summary>
internal sealed partial class GitHubMirrorService(HttpClient http)
{
    private const string OfficialGitHub = "https://github.com";
    private const string MirrorSourcePageUrl = "https://github.akams.cn/";
    private const int ProbeBytesCount = 1_048_576; // 1 MB
    private const int MinValidPartialProbeBytes = 16_384; // 16 KB
    private const int SpeedTestBatchSize = 10;
    private const int DownloadConcurrency = 4;
    private const long MultiPartMinSizeBytes = 2 * 1024 * 1024; // 2 MB
    private static readonly TimeSpan MirrorFetchTimeout = TimeSpan.FromSeconds(8);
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
        List<MirrorNode> nodes = await GetMirrorNodesAsync(ct).ConfigureAwait(false);
        bool anyHealthy = false;

        // 按每批 SpeedTestBatchSize（10）个节点分批测速并尝试下载，避免一次性并发探测大量节点
        for (int offset = 0; offset < nodes.Count; offset += SpeedTestBatchSize)
        {
            ct.ThrowIfCancellationRequested();

            int batchCount = Math.Min(SpeedTestBatchSize, nodes.Count - offset);
            List<MirrorNode> batch = nodes.GetRange(offset, batchCount);
            int batchNumber = (offset / SpeedTestBatchSize) + 1;
            int totalBatches = (nodes.Count + SpeedTestBatchSize - 1) / SpeedTestBatchSize;

            Logger.Log(
                $"开始测速第 {batchNumber}/{totalBatches} 批节点（共 {batch.Count} 个）...",
                LogLevel.Information
            );

            batch = await SpeedTestAsync(batch, originalDownloadUrl, ct).ConfigureAwait(false);

            List<MirrorNode> candidates = [.. batch.Where(n => n.Latency >= 0)];
            if (candidates.Count == 0)
            {
                Logger.Log(
                    $"第 {batchNumber}/{totalBatches} 批节点测速均未通过，继续检测下一批...",
                    LogLevel.Warning
                );
                continue;
            }

            anyHealthy = true;

            // 尝试从当前批次最快的节点下载，失败则 fallback 到下一个
            foreach (MirrorNode node in candidates)
            {
                ct.ThrowIfCancellationRequested();
                string downloadUrl = BuildMirrorDownloadUrl(node.Url, originalDownloadUrl);

                try
                {
                    await DownloadBestStrategyAsync(
                            _http,
                            downloadUrl,
                            node,
                            destPath,
                            expectedSize,
                            progress,
                            ct
                        )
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
        }

        if (!anyHealthy)
        {
            Logger.Log("所有批次节点测速均未通过，尝试 Hosts 直连兜底.", LogLevel.Warning);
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

    private async Task<List<MirrorNode>> GetMirrorNodesAsync(CancellationToken ct)
    {
        List<MirrorNode> nodes = [new() { Name = "GitHub (官方)", Url = OfficialGitHub }];

        List<MirrorNode> dynamicNodes = await FetchAkamsMirrorNodesAsync(ct).ConfigureAwait(false);
        if (dynamicNodes.Count > 0)
        {
            Logger.Log(
                $"从 github.akams.cn 动态获取到 {dynamicNodes.Count} 个镜像节点.",
                LogLevel.Information
            );
            nodes.AddRange(dynamicNodes);
            return nodes;
        }

        Logger.Log("未能从 github.akams.cn 获取镜像节点，回退使用内置镜像列表.", LogLevel.Warning);
        foreach (string url in FallbackMirrors)
        {
            nodes.Add(new MirrorNode { Name = new Uri(url).Host, Url = url });
        }

        return nodes;
    }

    /// <summary>
    /// 从 https://github.akams.cn/ 的前端 Next.js JS chunk 中动态提取镜像节点列表.
    /// </summary>
    private async Task<List<MirrorNode>> FetchAkamsMirrorNodesAsync(CancellationToken ct)
    {
        using CancellationTokenSource fetchCts = CancellationTokenSource.CreateLinkedTokenSource(
            ct
        );
        fetchCts.CancelAfter(MirrorFetchTimeout);

        try
        {
            string html = await GetStringWithUserAgentAsync(MirrorSourcePageUrl, fetchCts.Token)
                .ConfigureAwait(false);

            HashSet<string> chunkPaths = [with(StringComparer.Ordinal)];
            foreach (Match chunkMatch in NextChunkPathRegex().Matches(html))
            {
                chunkPaths.Add(chunkMatch.Value);
            }

            if (chunkPaths.Count == 0)
            {
                return [];
            }

            Uri baseUri = new(MirrorSourcePageUrl);
            foreach (string chunkPath in chunkPaths)
            {
                fetchCts.Token.ThrowIfCancellationRequested();

                string chunkUrl = new Uri(baseUri, chunkPath).AbsoluteUri;
                string js;
                try
                {
                    js = await GetStringWithUserAgentAsync(chunkUrl, fetchCts.Token)
                        .ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    Logger.Log($"拉取镜像节点脚本失败 ({chunkPath}): {ex.Message}", LogLevel.Debug);
                    continue;
                }

                List<MirrorNode> parsed = ParseAkamsNodesFromScript(js);
                if (parsed.Count > 0)
                {
                    return parsed;
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.Log($"从 github.akams.cn 获取镜像节点失败: {ex.Message}", LogLevel.Warning);
        }

        return [];
    }

    private async Task<string> GetStringWithUserAgentAsync(string url, CancellationToken ct)
    {
        using HttpRequestMessage req = new(HttpMethod.Get, url);
        req.Headers.UserAgent.Add(new ProductInfoHeaderValue("PhoenixReadCopilot", "1.0"));

        using HttpResponseMessage resp = await _http
            .SendAsync(req, HttpCompletionOption.ResponseContentRead, ct)
            .ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();

        return await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
    }

    private static List<MirrorNode> ParseAkamsNodesFromScript(string script)
    {
        MatchCollection matches = AkamsNodeRegex().Matches(script);
        if (matches.Count == 0)
        {
            return [];
        }

        IdnMapping idn = new();
        HashSet<string> seenHosts = [with(StringComparer.OrdinalIgnoreCase)];
        List<MirrorNode> contributeNodes = [];
        List<MirrorNode> searchNodes = [];

        foreach (Match match in matches)
        {
            string label = match.Groups["label"].Value;
            string rawHost = match.Groups["value"].Value.Trim().Trim('/');
            if (string.IsNullOrEmpty(rawHost))
            {
                continue;
            }

            string asciiHost;
            try
            {
                asciiHost = idn.GetAscii(rawHost);
            }
            catch (ArgumentException)
            {
                continue;
            }

            if (!seenHosts.Add(asciiHost))
            {
                continue;
            }

            string url = $"https://{asciiHost}";
            if (
                !Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)
                || uri.Scheme != Uri.UriSchemeHttps
            )
            {
                continue;
            }

            MirrorNode node = new() { Name = rawHost, Url = url };
            if (string.Equals(label, "contribute", StringComparison.Ordinal))
            {
                contributeNodes.Add(node);
            }
            else
            {
                searchNodes.Add(node);
            }
        }

        contributeNodes.AddRange(searchNodes);
        return contributeNodes;
    }

    [GeneratedRegex(@"/_next/static/chunks/[^""'\s<>]+\.js", RegexOptions.IgnoreCase)]
    private static partial Regex NextChunkPathRegex();

    [GeneratedRegex(@"\{label:""(?<label>contribute|search)"",value:""(?<value>[^""\s]+)""\}")]
    private static partial Regex AkamsNodeRegex();

    /// <summary>
    /// 对当前批次所有节点并发测速（整批最多等待 <see cref="ProbeTimeout"/>，不提前取消其他节点），
    /// 返回按纯下载吞吐量降序排列的节点列表（不可用的排在最后）.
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

        Task[] tasks = new Task[nodes.Count];
        for (int i = 0; i < nodes.Count; i++)
        {
            MirrorNode node = nodes[i];
            tasks[i] = TestNodeSpeedAsync(node, testUrl, probeCts.Token);
        }

        await Task.WhenAll(tasks).ConfigureAwait(false);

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

                // 优先按纯下载吞吐量降序排列，相同时按首字节延迟升序
                int speedCmp = b.BytesPerSecond.CompareTo(a.BytesPerSecond);
                return speedCmp != 0 ? speedCmp : a.Latency.CompareTo(b.Latency);
            }
        );

        foreach (MirrorNode node in nodes.Where(n => n.Latency >= 0))
        {
            Logger.Log(
                $"测速结果: {node.Name} | 速度 {node.BytesPerSecond / 1024d / 1024d:F2} MB/s | TTFB {node.Latency} ms | Range={(node.SupportsRange ? "是" : "否")}",
                LogLevel.Debug
            );
        }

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
        Stopwatch ttfbSw = Stopwatch.StartNew();
        Stopwatch? transferSw = null;
        int totalRead = 0;
        long ttfbMs = -1;
        bool validZipHeader = false;
        bool supportsRange = false;

        try
        {
            using HttpRequestMessage req = new(HttpMethod.Get, url);
            req.Headers.UserAgent.Add(new ProductInfoHeaderValue("PhoenixReadCopilot", "1.0"));
            req.Headers.Range = new RangeHeaderValue(0, ProbeBytesCount - 1);

            using HttpResponseMessage resp = await _http
                .SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct)
                .ConfigureAwait(false);

            ttfbSw.Stop();
            ttfbMs = ttfbSw.ElapsedMilliseconds;

            if (!resp.IsSuccessStatusCode || IsTextResponse(resp))
            {
                node.Latency = -1;
                node.BytesPerSecond = 0;
                node.SupportsRange = false;
                return;
            }

            supportsRange = resp.StatusCode == HttpStatusCode.PartialContent;

            await using Stream stream = await resp
                .Content.ReadAsStreamAsync(ct)
                .ConfigureAwait(false);

            byte[] buffer = new byte[32768];
            byte[] headerBytes = new byte[2];
            int headerCollected = 0;

            transferSw = Stopwatch.StartNew();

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
                    if (headerCollected == 2)
                    {
                        validZipHeader = headerBytes[0] == (byte)'P' && headerBytes[1] == (byte)'K';
                        if (!validZipHeader)
                        {
                            node.Latency = -1;
                            node.BytesPerSecond = 0;
                            node.SupportsRange = false;
                            return;
                        }
                    }
                }

                totalRead += read;
            }

            transferSw.Stop();

            if (!validZipHeader || totalRead < 2)
            {
                node.Latency = -1;
                node.BytesPerSecond = 0;
                node.SupportsRange = false;
                return;
            }

            double elapsedSeconds = Math.Max(transferSw.Elapsed.TotalSeconds, 0.001);
            node.Latency = ttfbMs;
            node.BytesPerSecond = totalRead / elapsedSeconds;
            node.SupportsRange = supportsRange;
        }
        catch (OperationCanceledException)
        {
            transferSw?.Stop();

            // 探测超时时若已校验 ZIP 头并下载了足够字节，仍按实测纯吞吐量保留为有效候选
            if (validZipHeader && totalRead >= MinValidPartialProbeBytes && transferSw is not null)
            {
                double elapsedSeconds = Math.Max(transferSw.Elapsed.TotalSeconds, 0.001);
                node.Latency = ttfbMs;
                node.BytesPerSecond = totalRead / elapsedSeconds;
                node.SupportsRange = supportsRange;
            }
            else
            {
                node.Latency = -1;
                node.BytesPerSecond = 0;
                node.SupportsRange = false;
            }
        }
        catch
        {
            node.Latency = -1;
            node.BytesPerSecond = 0;
            node.SupportsRange = false;
        }
    }

    private static async Task DownloadBestStrategyAsync(
        HttpClient client,
        string url,
        MirrorNode node,
        string destPath,
        long expectedSize,
        IProgress<(long Downloaded, long Total)>? progress,
        CancellationToken ct
    )
    {
        if (node.SupportsRange && expectedSize >= MultiPartMinSizeBytes)
        {
            try
            {
                Logger.Log(
                    $"使用 {DownloadConcurrency} 线程分片下载: {node.Name} ({expectedSize / 1024d / 1024d:F2} MB)",
                    LogLevel.Information
                );
                await DownloadFileSegmentedAsync(
                        client,
                        url,
                        destPath,
                        expectedSize,
                        DownloadConcurrency,
                        progress,
                        ct
                    )
                    .ConfigureAwait(false);
                return;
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
                    $"从 {node.Name} 分片下载失败，回退单线程下载: {ex.Message}",
                    LogLevel.Warning
                );
            }
        }

        await DownloadFileAsync(client, url, destPath, expectedSize, progress, ct)
            .ConfigureAwait(false);
    }

    private static async Task DownloadFileSegmentedAsync(
        HttpClient client,
        string url,
        string destPath,
        long totalBytes,
        int concurrency,
        IProgress<(long Downloaded, long Total)>? progress,
        CancellationToken ct
    )
    {
        using Microsoft.Win32.SafeHandles.SafeFileHandle fileHandle = File.OpenHandle(
            destPath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            FileOptions.Asynchronous,
            preallocationSize: totalBytes
        );

        long segmentSize = totalBytes / concurrency;
        long totalDownloaded = 0;

        using CancellationTokenSource segCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        Task[] tasks = new Task[concurrency];

        for (int i = 0; i < concurrency; i++)
        {
            long start = i * segmentSize;
            long end = i == concurrency - 1 ? totalBytes - 1 : start + segmentSize - 1;
            int segmentIndex = i;

            tasks[i] = Task.Run(
                async () =>
                {
                    try
                    {
                        await DownloadSegmentAsync(
                                client,
                                url,
                                fileHandle,
                                start,
                                end,
                                segmentIndex == 0,
                                bytes =>
                                {
                                    long current = Interlocked.Add(ref totalDownloaded, bytes);
                                    progress?.Report((current, totalBytes));
                                },
                                segCts.Token
                            )
                            .ConfigureAwait(false);
                    }
                    catch
                    {
                        await segCts.CancelAsync().ConfigureAwait(false);
                        throw;
                    }
                },
                ct
            );
        }

        await Task.WhenAll(tasks).ConfigureAwait(false);

        if (Interlocked.Read(ref totalDownloaded) != totalBytes)
        {
            throw new IOException(
                $"分片下载不完整（已下载 {totalDownloaded} / 期望 {totalBytes} 字节）。"
            );
        }
    }

    private static async Task DownloadSegmentAsync(
        HttpClient client,
        string url,
        Microsoft.Win32.SafeHandles.SafeFileHandle fileHandle,
        long start,
        long end,
        bool checkZipHeader,
        Action<int> onBytesRead,
        CancellationToken ct
    )
    {
        long expectedLength = end - start + 1;

        using HttpRequestMessage req = new(HttpMethod.Get, url);
        req.Headers.UserAgent.Add(new ProductInfoHeaderValue("PhoenixReadCopilot", "1.0"));
        req.Headers.Range = new RangeHeaderValue(start, end);

        using HttpResponseMessage resp = await client
            .SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct)
            .ConfigureAwait(false);

        if (resp.StatusCode != HttpStatusCode.PartialContent)
        {
            throw new InvalidOperationException(
                $"服务器未返回 206 Partial Content（实际 {(int)resp.StatusCode}）。"
            );
        }

        if (IsTextResponse(resp))
        {
            throw new InvalidDataException("服务器返回了网页或文本错误响应，而非更新包分片。");
        }

        await using Stream srcStream = await resp
            .Content.ReadAsStreamAsync(ct)
            .ConfigureAwait(false);

        byte[] buffer = new byte[81920];
        long written = 0;
        byte[] headerBytes = new byte[2];
        int headerCollected = 0;

        while (written < expectedLength)
        {
            using CancellationTokenSource stallCts =
                CancellationTokenSource.CreateLinkedTokenSource(ct);
            stallCts.CancelAfter(ReadStallTimeout);

            int maxToRead = (int)Math.Min(buffer.Length, expectedLength - written);
            int bytesRead;
            try
            {
                bytesRead = await srcStream
                    .ReadAsync(buffer.AsMemory(0, maxToRead), stallCts.Token)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new TimeoutException("分片下载超时（连接无响应）。");
            }

            if (bytesRead <= 0)
            {
                break;
            }

            if (checkZipHeader && headerCollected < 2)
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

            await RandomAccess
                .WriteAsync(fileHandle, buffer.AsMemory(0, bytesRead), start + written, ct)
                .ConfigureAwait(false);
            written += bytesRead;
            onBytesRead(bytesRead);
        }

        if (written != expectedLength)
        {
            throw new IOException(
                $"分片 [{start}-{end}] 下载不完整（已写入 {written} / 期望 {expectedLength} 字节）。"
            );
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
