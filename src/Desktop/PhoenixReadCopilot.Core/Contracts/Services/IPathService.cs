namespace PhoenixReadCopilot.Core.Contracts.Services;

public interface IPathService
{
    /// <summary>
    /// 应用数据根目录.
    /// </summary>
    string RootFolderPath { get; }

    /// <summary>
    /// 设置文件夹路径.
    /// </summary>
    string SettingsFolderPath { get; }

    /// <summary>
    /// 日志文件夹路径.
    /// </summary>
    string LogFolderPath { get; }

    /// <summary>
    /// 临时文件夹路径.
    /// </summary>
    string TempFolderPath { get; }

    /// <summary>
    /// 缓存文件夹路径.
    /// </summary>
    string CacheFolderPath { get; }

    /// <summary>
    /// 认证文件夹路径.
    /// </summary>
    string AuthFolderPath { get; }

    /// <summary>
    /// 媒体URL缓存文件夹路径 (Cache/Media).
    /// </summary>
    string MediaFolderPath { get; }

    /// <summary>
    /// 图片缩略图缓存文件夹路径 (Cache/Images).
    /// </summary>
    string ImageCacheFolderPath { get; }

    /// <summary>
    /// 用户数据根目录 (Users).
    /// </summary>
    string UsersFolderPath { get; }

    /// <summary>
    /// 系统下载文件夹路径（不默认创建，使用时再创建）.
    /// </summary>
    string SystemDownloadsFolder { get; }

    /// <summary>
    /// 获取指定用户与业务分类的存储目录路径 (Users/{userKey}/{category}).
    /// </summary>
    string GetUserFolderPath(string userKey, string category);

    /// <summary>
    /// 清除所有数据.
    /// </summary>
    Task ClearAllData();
}
