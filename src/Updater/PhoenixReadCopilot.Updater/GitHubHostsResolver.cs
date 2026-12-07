using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;

namespace PhoenixReadCopilot.Updater;

/// <summary>
/// 从 GitHub520 hosts 源获取最新的 GitHub IP 映射，通过 <see cref="SocketsHttpHandler.ConnectCallback"/>
/// 绕过 DNS 污染（无需管理员权限修改系统 hosts 文件）.
/// </summary>
internal static class GitHubHostsResolver
{
    private static readonly string[] HostsUrls =
    [
        "https://cdn.jsdelivr.net/gh/521xueweihan/GitHub520@main/hosts",
        "https://raw.hellogithub.com/hosts",
    ];

    /// <summary>
    /// 从远程 hosts 源拉取域名到 IP 的映射字典.
    /// </summary>
    internal static async Task<Dictionary<string, IPAddress>> FetchHostsMapAsync(
        HttpClient http,
        TextWriter? log = null,
        CancellationToken ct = default
    )
    {
        Dictionary<string, IPAddress> map = [with(StringComparer.OrdinalIgnoreCase)];

        foreach (string url in HostsUrls)
        {
            try
            {
                using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(
                    ct
                );
                cts.CancelAfter(TimeSpan.FromSeconds(6));

                using HttpResponseMessage resp = await http.GetAsync(url, cts.Token)
                    .ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode)
                {
                    continue;
                }

                string content = await resp
                    .Content.ReadAsStringAsync(cts.Token)
                    .ConfigureAwait(false);
                ParseHostsContent(content, map);

                if (map.Count > 0)
                {
                    await log?.WriteLineAsync(
                        $"已从 {url} 获取到 {map.Count} 条 GitHub hosts 映射.",
                        cts.Token
                    );
                    return map;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                await log?.WriteLineAsync($"获取 hosts ({url}) 失败: {ex.Message}", ct);
            }
        }

        return map;
    }

    /// <summary>
    /// 创建使用指定 hosts 映射的 <see cref="HttpClient"/>.
    /// </summary>
    internal static HttpClient CreateHttpClientWithHosts(
        IReadOnlyDictionary<string, IPAddress> hostsMap
    )
    {
        SocketsHttpHandler handler = new()
        {
            ConnectCallback = async (context, token) =>
            {
                string host = context.DnsEndPoint.Host;
                int port = context.DnsEndPoint.Port;

                Socket socket = new(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };

                try
                {
                    if (hostsMap.TryGetValue(host, out IPAddress? ip))
                    {
                        await socket.ConnectAsync(ip, port, token).ConfigureAwait(false);
                    }
                    else
                    {
                        await socket.ConnectAsync(context.DnsEndPoint, token).ConfigureAwait(false);
                    }

                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            },
        };

        HttpClient client = new(handler);
        client.DefaultRequestHeaders.UserAgent.Add(
            new ProductInfoHeaderValue("PhoenixReadCopilot", "1.0")
        );
        return client;
    }

    private static void ParseHostsContent(string content, Dictionary<string, IPAddress> map)
    {
        using StringReader reader = new(content);
        while (reader.ReadLine() is { } line)
        {
            line = line.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            int commentIndex = line.IndexOf('#');
            if (commentIndex >= 0)
            {
                line = line[..commentIndex].Trim();
            }

            string[] parts = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && IPAddress.TryParse(parts[0], out IPAddress? ip))
            {
                for (int i = 1; i < parts.Length; i++)
                {
                    map.TryAdd(parts[i], ip);
                }
            }
        }
    }
}
