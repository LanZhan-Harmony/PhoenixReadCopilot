using PhoenixReadApi;

namespace PhoenixReadCopilot.Core.Contracts.Services;

/// <summary>
/// 历史记录变更事件参数.
/// </summary>
public sealed class HistoryChangedEventArgs(PhoenixContentType? contentType) : EventArgs
{
    /// <summary>
    /// 发生变更的内容类型；为 null 时表示全部分区（如切换登录账号）.
    /// </summary>
    public PhoenixContentType? ContentType { get; } = contentType;
}

/// <summary>
/// 播放/阅读历史记录服务契约（Users/{userKey}/History 存轻量进度索引，Cache/Metadata 存共享详情）.
/// </summary>
public interface IHistoryService
{
    /// <summary>
    /// 历史记录变更事件（上报、删除、清空或切换登录状态时触发）.
    /// </summary>
    event EventHandler<HistoryChangedEventArgs>? HistoryChanged;

    /// <summary>
    /// 上报短剧观看历史与精细播放进度.
    /// </summary>
    Task ReportDramaHistoryAsync(
        string dramaId,
        string videoId,
        int episodeNumber,
        long currentPositionMs,
        long durationMs,
        Drama? drama = null,
        bool reportOnline = true,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 上报视频合集观看历史与精细播放进度.
    /// </summary>
    Task ReportVideoAlbumHistoryAsync(
        string albumId,
        string videoId,
        int videoIndex,
        long currentPositionMs,
        long durationMs,
        VideoAlbum? album = null,
        bool reportOnline = true,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 上报独立短视频观看历史与精细播放进度.
    /// </summary>
    Task ReportShortVideoHistoryAsync(
        string videoId,
        long currentPositionMs,
        long durationMs,
        ShortVideo? video = null,
        bool reportOnline = true,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 上报图文帖子浏览历史（图文类型不上报播放进度）.
    /// </summary>
    Task ReportPostHistoryAsync(
        string postId,
        Post? post = null,
        bool reportOnline = true,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 上报小说阅读历史与精细段落进度.
    /// </summary>
    Task ReportNovelHistoryAsync(
        string novelId,
        string chapterId,
        int chapterIndex,
        double chapterProgressPercent,
        double overallProgressRate,
        int paragraphIndex = 0,
        int paragraphOffset = 0,
        Novel? novel = null,
        bool reportOnline = true,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 查询云端小说精细阅读进度（未登录或无记录时返回 null）.
    /// </summary>
    Task<ProgressRecord?> GetNovelProgressAsync(
        string novelId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 上报漫画阅读历史与精细图片进度.
    /// </summary>
    Task ReportComicHistoryAsync(
        string comicId,
        string chapterId,
        int chapterIndex,
        int imageIndex,
        double chapterProgressPercent,
        double overallProgressRate,
        Comic? comic = null,
        bool reportOnline = true,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 查询云端漫画精细阅读进度（未登录或无记录时返回 null）.
    /// </summary>
    Task<ProgressRecord?> GetComicProgressAsync(
        string comicId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 上报有声听书收听历史与精细播放进度.
    /// </summary>
    Task ReportAudiobookHistoryAsync(
        string audiobookId,
        string listenBookId,
        string chapterId,
        int chapterIndex,
        long currentPositionMs,
        double chapterProgressPercent,
        double overallProgressRate,
        int toneId = 0,
        Audiobook? audiobook = null,
        bool reportOnline = true,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 查询云端有声听书精细收听进度（未登录或无记录时返回 null）.
    /// </summary>
    Task<ProgressRecord?> GetAudiobookProgressAsync(
        string listenBookId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 分页获取短剧观看历史.
    /// </summary>
    Task<HistoryPage<Drama>> GetDramaHistoryAsync(
        int count = 20,
        int offset = 0,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 分页获取视频合集观看历史.
    /// </summary>
    Task<HistoryPage<VideoAlbum>> GetVideoAlbumHistoryAsync(
        int count = 20,
        int offset = 0,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 分页获取短视频观看历史.
    /// </summary>
    Task<HistoryPage<ShortVideo>> GetShortVideoHistoryAsync(
        int count = 20,
        int offset = 0,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 分页获取图文帖子浏览历史.
    /// </summary>
    Task<HistoryPage<Post>> GetPostHistoryAsync(
        int count = 20,
        int offset = 0,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 分页获取小说与漫画阅读历史.
    /// </summary>
    Task<HistoryPage<BookHistoryItem>> GetBookHistoryAsync(
        int count = 20,
        int offset = 0,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 分页获取有声书收听历史.
    /// </summary>
    Task<HistoryPage<Audiobook>> GetAudiobookHistoryAsync(
        int count = 20,
        int offset = 0,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取本地播放的短剧观看历史（与在线历史通过 IsLocal 区分）.
    /// </summary>
    Task<IReadOnlyList<HistoryItem<Drama>>> GetLocalDramaHistoryAsync(
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取本地播放的视频合集观看历史（与在线历史通过 IsLocal 区分）.
    /// </summary>
    Task<IReadOnlyList<HistoryItem<VideoAlbum>>> GetLocalVideoAlbumHistoryAsync(
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取本地播放的短视频观看历史（与在线历史通过 IsLocal 区分）.
    /// </summary>
    Task<IReadOnlyList<HistoryItem<ShortVideo>>> GetLocalShortVideoHistoryAsync(
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取本地浏览的图文帖子历史（与在线历史通过 IsLocal 区分）.
    /// </summary>
    Task<IReadOnlyList<HistoryItem<Post>>> GetLocalPostHistoryAsync(
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取本地阅读的小说历史（与在线历史通过 IsLocal 区分）.
    /// </summary>
    Task<IReadOnlyList<HistoryItem<Novel>>> GetLocalNovelHistoryAsync(
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取本地阅读的漫画历史（与在线历史通过 IsLocal 区分）.
    /// </summary>
    Task<IReadOnlyList<HistoryItem<Comic>>> GetLocalComicHistoryAsync(
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取本地收听的有声听书历史（与在线历史通过 IsLocal 区分）.
    /// </summary>
    Task<IReadOnlyList<HistoryItem<Audiobook>>> GetLocalAudiobookHistoryAsync(
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 删除单条指定历史记录.
    /// </summary>
    Task DeleteHistoryAsync(
        HistoryDeleteEntry entry,
        bool deleteOnline = true,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 批量删除指定历史记录.
    /// </summary>
    Task DeleteHistoryBatchAsync(
        IReadOnlyList<HistoryDeleteEntry> entries,
        bool deleteOnline = true,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 清空指定内容类型的历史记录.
    /// </summary>
    Task ClearHistoryAsync(
        PhoenixContentType contentType = PhoenixContentType.Drama,
        CancellationToken cancellationToken = default
    );
}
