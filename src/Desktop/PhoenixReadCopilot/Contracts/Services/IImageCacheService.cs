namespace PhoenixReadCopilot.Contracts.Services;

/// <summary>
/// 图片缩略图缓存与解码限流服务.
/// </summary>
internal interface IImageCacheService
{
    /// <summary>
    /// 获取缓存后的本地图片文件 URI（远端图片将按目标宽度限流下载、缩放到合适尺寸并转存为本地 JPEG）.
    /// 非 HTTP(S) URI 将直接原样返回.
    /// </summary>
    Task<Uri?> GetCachedImageUriAsync(
        Uri sourceUri,
        int targetPhysicalWidth,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 清空内存路径索引（在外部删除缓存目录后调用）.
    /// </summary>
    void ClearMemoryIndex();
}
