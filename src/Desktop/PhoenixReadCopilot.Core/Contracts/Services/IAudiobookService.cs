using PhoenixReadApi;

namespace PhoenixReadCopilot.Core.Contracts.Services;

/// <summary>
/// 有声听书详情、推荐、音色字典、时间轴与流地址解析服务契约.
/// </summary>
public interface IAudiobookService
{
    /// <summary>
    /// 获取有声书完整详情与章节目录.
    /// </summary>
    Task<AudiobookDetails> GetAudiobookDetailsAsync(
        string audiobookId,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取主播其他有声书与“大家在听”推荐.
    /// </summary>
    Task<AudiobookRecommendations> GetRecommendationsAsync(
        string audiobookId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 批量获取章节级在线 TTS 音色列表（带内存缓存）.
    /// </summary>
    Task<AudiobookChapterTones?> GetChapterTonesAsync(
        string chapterId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 解析单章音频播放地址与 CENC AES-128 解密信息（不落盘密钥）.
    /// </summary>
    Task<AudiobookMedia> ResolveMediaAsync(
        string playbackBookId,
        string chapterId,
        int toneId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取单章时间轴高亮数据（带内存 LRU 缓存；无时间轴返回空列表）.
    /// </summary>
    Task<IReadOnlyList<AudiobookTimepoint>> GetTimepointsAsync(
        string playbackBookId,
        string chapterId,
        int toneId,
        CancellationToken cancellationToken = default
    );
}
