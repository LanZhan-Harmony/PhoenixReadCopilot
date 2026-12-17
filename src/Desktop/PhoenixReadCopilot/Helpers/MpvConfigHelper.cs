namespace PhoenixReadCopilot.Helpers;

/// <summary>
/// MPV 自定义配置文件辅助类.
/// </summary>
internal static class MpvConfigHelper
{
    private const string DefaultConfigContent = """
        # PhoenixReadCopilot MPV 自定义配置文件
        # 参考: https://mpv.io/manual/master/#configuration-files

        vo = gpu
        profile = fast
        hwdec = d3d11va
        demuxer-max-bytes = 32MiB
        demuxer-max-back-bytes = 8MiB
        demuxer-readahead-secs = 30
        """;

    /// <summary>
    /// 确保自定义 mpv.conf 文件存在并返回其路径.
    /// </summary>
    public static string EnsureConfigFile(string settingsFolderPath)
    {
        Directory.CreateDirectory(settingsFolderPath);
        string configPath = Path.Combine(settingsFolderPath, "mpv.conf");
        if (!File.Exists(configPath))
        {
            File.WriteAllText(configPath, DefaultConfigContent);
        }

        return configPath;
    }
}
