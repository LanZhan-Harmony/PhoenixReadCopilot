namespace PhoenixReadCopilot.Core.Compatibility;

/// <summary>
/// 历史版本下载目录旧文件名迁移器（数个版本后可随 Compatibility 目录一并删除）.
/// </summary>
public static class LegacyPostFileMigrator
{
    private const string LegacyMarkdownFileName = "article.md";
    private const string CurrentMarkdownFileName = "post.md";

    /// <summary>
    /// 将下载目录中的旧版 article.md 重命名为 post.md（若目标已存在则不覆盖）.
    /// </summary>
    public static void MigrateMarkdownFile(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath))
        {
            return;
        }

        string legacyPath = Path.Combine(folderPath, LegacyMarkdownFileName);
        string currentPath = Path.Combine(folderPath, CurrentMarkdownFileName);
        if (!File.Exists(legacyPath) || File.Exists(currentPath))
        {
            return;
        }

        try
        {
            File.Move(legacyPath, currentPath);
        }
        catch
        {
            // 忽略并发或占用导致的瞬时失败，下次扫描再重试
        }
    }
}
