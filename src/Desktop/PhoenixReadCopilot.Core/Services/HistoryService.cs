using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Compatibility;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Storage;
using ZLogger;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 播放/阅读历史记录服务实现（Users/{userKey}/History 存轻量进度索引，Cache/Metadata 存共享详情）.
/// </summary>
public sealed class HistoryService : IHistoryService
{
    private readonly PhoenixReadApiClient _apiClient;
    private readonly IAuthenticationService _authService;
    private readonly IMediaMetadataCacheService _metadataCache;
    private readonly ILogger<HistoryService> _logger;

    private readonly UserScopedJsonStore<StoredHistoryIndex> _dramaStore;
    private readonly UserScopedJsonStore<StoredHistoryIndex> _videoAlbumStore;
    private readonly UserScopedJsonStore<StoredHistoryIndex> _shortVideoStore;
    private readonly UserScopedJsonStore<StoredHistoryIndex> _postStore;
    private readonly UserScopedJsonStore<StoredHistoryIndex> _novelStore;
    private readonly UserScopedJsonStore<StoredHistoryIndex> _comicStore;
    private readonly UserScopedJsonStore<StoredHistoryIndex> _audiobookStore;

    private int _authEpoch;

    /// <inheritdoc/>
    public event EventHandler<HistoryChangedEventArgs>? HistoryChanged;

    public HistoryService(
        PhoenixReadApiClient apiClient,
        IAuthenticationService authService,
        IPathService pathService,
        IMediaMetadataCacheService metadataCache,
        ILogger<HistoryService> logger
    )
    {
        _apiClient = apiClient;
        _authService = authService;
        _metadataCache = metadataCache;
        _logger = logger;

        _dramaStore = CreateStore(authService, pathService, logger, "drama.json");
        _videoAlbumStore = CreateStore(authService, pathService, logger, "video_album.json");
        _shortVideoStore = CreateStore(authService, pathService, logger, "short_video.json");
        _postStore = CreateStore(authService, pathService, logger, "post.json");
        _novelStore = CreateStore(authService, pathService, logger, "book.json");
        _comicStore = CreateStore(authService, pathService, logger, "comic.json");
        _audiobookStore = CreateStore(authService, pathService, logger, "audiobook.json");

        _authService.StateChanged += OnAuthStateChanged;
    }

    private static UserScopedJsonStore<StoredHistoryIndex> CreateStore(
        IAuthenticationService authService,
        IPathService pathService,
        ILogger logger,
        string fileName
    ) =>
        new(
            authService,
            pathService,
            logger,
            "History",
            fileName,
            x => x.Id,
            LegacyJsonMigrator.MigrateHistoryIndexJson
        );

    private void OnAuthStateChanged(object? sender, bool isAuthenticated)
    {
        int epoch = Interlocked.Increment(ref _authEpoch);
        _ = ResetCachesOnAuthChangedAsync(epoch);
    }

    private async Task ResetCachesOnAuthChangedAsync(int epoch)
    {
        if (epoch == Volatile.Read(ref _authEpoch))
        {
            await Task.WhenAll(
                _dramaStore.ResetAsync(),
                _videoAlbumStore.ResetAsync(),
                _shortVideoStore.ResetAsync(),
                _postStore.ResetAsync(),
                _novelStore.ResetAsync(),
                _comicStore.ResetAsync(),
                _audiobookStore.ResetAsync()
            );
        }

        HistoryChanged?.Invoke(this, new HistoryChangedEventArgs(null));
    }

    /// <inheritdoc/>
    public async Task ReportDramaHistoryAsync(
        string dramaId,
        string videoId,
        int episodeNumber,
        long currentPositionMs,
        long durationMs,
        Drama? drama = null,
        bool reportOnline = true,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dramaId);
        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        long posMs = Math.Max(0, currentPositionMs);
        long durMs = Math.Max(0, durationMs);
        int epNum = episodeNumber > 0 ? episodeNumber : 1;

        if (reportOnline)
        {
            await ReportOnlineAsync(
                HistoryUpdate.FromDrama(
                    dramaId: dramaId,
                    videoId: videoId,
                    episodeNumber: epNum,
                    currentPositionMs: posMs,
                    accumulatedPlayTimeMs: posMs,
                    updatedAtUnixMilliseconds: nowMs
                ),
                ProgressUpdate.FromDrama(
                    dramaId: dramaId,
                    videoId: videoId,
                    currentPositionMs: posMs,
                    accumulatedPlayTimeMs: durMs,
                    updatedAtUnixMilliseconds: nowMs
                ),
                cancellationToken
            );
        }

        if (reportOnline && drama is not null)
        {
            await _metadataCache.UpsertDramasAsync([drama], cancellationToken);
        }

        await UpsertIndexAsync(
            _dramaStore,
            PhoenixContentType.Drama,
            new StoredHistoryIndex
            {
                Id = dramaId,
                IsLocal = !reportOnline,
                VideoId = videoId,
                ItemNumber = epNum,
                CurrentPositionMs = posMs,
                DurationMs = durMs,
                UpdatedAtUnixMilliseconds = nowMs,
            },
            cancellationToken
        );
    }

    /// <inheritdoc/>
    public async Task ReportVideoAlbumHistoryAsync(
        string albumId,
        string videoId,
        int videoIndex,
        long currentPositionMs,
        long durationMs,
        VideoAlbum? album = null,
        bool reportOnline = true,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(albumId);
        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        long posMs = Math.Max(0, currentPositionMs);
        long durMs = Math.Max(0, durationMs);
        int epNum = videoIndex > 0 ? videoIndex : 1;

        if (reportOnline)
        {
            await ReportOnlineAsync(
                HistoryUpdate.FromVideoAlbum(
                    albumId: albumId,
                    videoId: videoId,
                    episodeNumber: epNum,
                    currentPositionMs: posMs,
                    accumulatedPlayTimeMs: posMs,
                    updatedAtUnixMilliseconds: nowMs
                ),
                ProgressUpdate.FromVideoAlbum(
                    albumId: albumId,
                    videoId: videoId,
                    currentPositionMs: posMs,
                    accumulatedPlayTimeMs: durMs,
                    updatedAtUnixMilliseconds: nowMs
                ),
                cancellationToken
            );
        }

        if (reportOnline && album is not null)
        {
            await _metadataCache.UpsertVideoAlbumsAsync([album], cancellationToken);
        }

        await UpsertIndexAsync(
            _videoAlbumStore,
            PhoenixContentType.VideoAlbum,
            new StoredHistoryIndex
            {
                Id = albumId,
                IsLocal = !reportOnline,
                VideoId = videoId,
                ItemNumber = epNum,
                CurrentPositionMs = posMs,
                DurationMs = durMs,
                UpdatedAtUnixMilliseconds = nowMs,
            },
            cancellationToken
        );
    }

    /// <inheritdoc/>
    public async Task ReportShortVideoHistoryAsync(
        string videoId,
        long currentPositionMs,
        long durationMs,
        ShortVideo? video = null,
        bool reportOnline = true,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(videoId);
        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        long posMs = Math.Max(0, currentPositionMs);
        long durMs = Math.Max(0, durationMs);

        if (reportOnline)
        {
            await ReportOnlineAsync(
                HistoryUpdate.FromShortVideo(
                    videoId: videoId,
                    currentPositionMs: posMs,
                    accumulatedPlayTimeMs: posMs,
                    updatedAtUnixMilliseconds: nowMs
                ),
                ProgressUpdate.FromShortVideo(
                    videoId: videoId,
                    currentPositionMs: posMs,
                    accumulatedPlayTimeMs: durMs,
                    updatedAtUnixMilliseconds: nowMs
                ),
                cancellationToken
            );
        }

        if (reportOnline && video is not null)
        {
            await _metadataCache.UpsertShortVideosAsync([video], cancellationToken);
        }

        await UpsertIndexAsync(
            _shortVideoStore,
            PhoenixContentType.ShortVideo,
            new StoredHistoryIndex
            {
                Id = videoId,
                IsLocal = !reportOnline,
                VideoId = videoId,
                ItemNumber = 1,
                CurrentPositionMs = posMs,
                DurationMs = durMs,
                UpdatedAtUnixMilliseconds = nowMs,
            },
            cancellationToken
        );
    }

    /// <inheritdoc/>
    public async Task ReportPostHistoryAsync(
        string postId,
        Post? post = null,
        bool reportOnline = true,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(postId);
        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        if (reportOnline)
        {
            await ReportOnlineAsync(
                HistoryUpdate.FromPost(postId, nowMs),
                progressUpdate: null,
                cancellationToken
            );
        }

        if (reportOnline && post is not null)
        {
            await _metadataCache.UpsertPostsAsync([post], cancellationToken);
        }

        await UpsertIndexAsync(
            _postStore,
            PhoenixContentType.Post,
            new StoredHistoryIndex
            {
                Id = postId,
                IsLocal = !reportOnline,
                UpdatedAtUnixMilliseconds = nowMs,
            },
            cancellationToken
        );
    }

    /// <inheritdoc/>
    public async Task ReportNovelHistoryAsync(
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
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(novelId);
        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        int safeChapterIndex = Math.Max(0, chapterIndex);
        int safeParagraphIndex = Math.Max(0, paragraphIndex);
        int safeParagraphOffset = Math.Max(0, paragraphOffset);

        if (reportOnline)
        {
            ProgressUpdate progress = ProgressUpdate.FromNovel(
                novelId: novelId,
                chapterId: chapterId,
                pageIndex: 0,
                pageProgressRate: (float)Math.Clamp(chapterProgressPercent / 100d, 0d, 1d),
                chapterProgressPercent: chapterProgressPercent.ToString(
                    "F4",
                    System.Globalization.CultureInfo.InvariantCulture
                ),
                overallProgressRate: overallProgressRate.ToString(
                    "F4",
                    System.Globalization.CultureInfo.InvariantCulture
                ),
                paragraphId: safeParagraphIndex.ToString(
                    System.Globalization.CultureInfo.InvariantCulture
                ),
                paragraphOffset: safeParagraphOffset,
                position: new ReadingPosition
                {
                    StartContainerIndex = safeParagraphIndex,
                    StartElementIndex = safeParagraphIndex,
                    StartElementOffset = safeParagraphOffset,
                },
                updatedAtUnixMilliseconds: nowMs
            );

            await ReportOnlineAsync(
                HistoryUpdate.FromNovel(novelId, safeChapterIndex, nowMs),
                progress,
                cancellationToken
            );
        }

        if (reportOnline && novel is not null)
        {
            await _metadataCache.UpsertNovelsAsync([novel], cancellationToken);
        }

        await UpsertIndexAsync(
            _novelStore,
            PhoenixContentType.Book,
            new StoredHistoryIndex
            {
                Id = novelId,
                IsLocal = !reportOnline,
                VideoId = chapterId,
                ItemNumber = safeChapterIndex + 1,
                UpdatedAtUnixMilliseconds = nowMs,
            },
            cancellationToken
        );
    }

    /// <inheritdoc/>
    public async Task<ProgressRecord?> GetNovelProgressAsync(
        string novelId,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(novelId) || !_authService.IsAuthenticated)
        {
            return null;
        }

        try
        {
            return await _apiClient.GetProgressAsync(
                ProgressQuery.FromNovel(novelId.Trim()),
                cancellationToken
            );
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"查询云端小说阅读进度失败: novelId={novelId}");
            return null;
        }
    }

    /// <inheritdoc/>
    public async Task ReportComicHistoryAsync(
        string comicId,
        string chapterId,
        int chapterIndex,
        int imageIndex,
        double chapterProgressPercent,
        double overallProgressRate,
        Comic? comic = null,
        bool reportOnline = true,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(comicId);
        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        int safeChapterIndex = Math.Max(0, chapterIndex);
        int safeImageIndex = Math.Max(0, imageIndex);

        if (reportOnline)
        {
            ProgressUpdate progress = ProgressUpdate.FromComic(
                comicId: comicId,
                chapterId: chapterId,
                pageIndex: safeImageIndex,
                pageProgressRate: (float)Math.Clamp(chapterProgressPercent / 100d, 0d, 1d),
                chapterProgressPercent: chapterProgressPercent.ToString(
                    "F4",
                    System.Globalization.CultureInfo.InvariantCulture
                ),
                overallProgressRate: overallProgressRate.ToString(
                    "F4",
                    System.Globalization.CultureInfo.InvariantCulture
                ),
                updatedAtUnixMilliseconds: nowMs
            );

            await ReportOnlineAsync(
                HistoryUpdate.FromComic(comicId, safeChapterIndex, nowMs),
                progress,
                cancellationToken
            );
        }

        if (reportOnline && comic is not null)
        {
            await _metadataCache.UpsertComicsAsync([comic], cancellationToken);
        }

        await UpsertIndexAsync(
            _comicStore,
            PhoenixContentType.Book,
            new StoredHistoryIndex
            {
                Id = comicId,
                IsLocal = !reportOnline,
                VideoId = chapterId,
                ItemNumber = safeChapterIndex + 1,
                UpdatedAtUnixMilliseconds = nowMs,
            },
            cancellationToken
        );
    }

    /// <inheritdoc/>
    public async Task<ProgressRecord?> GetComicProgressAsync(
        string comicId,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(comicId) || !_authService.IsAuthenticated)
        {
            return null;
        }

        try
        {
            return await _apiClient.GetProgressAsync(
                ProgressQuery.FromComic(comicId.Trim()),
                cancellationToken
            );
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"查询云端漫画阅读进度失败: comicId={comicId}");
            return null;
        }
    }

    /// <inheritdoc/>
    public async Task ReportAudiobookHistoryAsync(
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
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(audiobookId);
        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        int safeChapterIndex = Math.Max(0, chapterIndex);
        string safeListenBookId = !string.IsNullOrWhiteSpace(listenBookId)
            ? listenBookId.Trim()
            : audiobookId.Trim();

        if (reportOnline)
        {
            ProgressUpdate progress = ProgressUpdate.FromAudiobook(
                audiobookId: safeListenBookId,
                chapterId: chapterId,
                currentPositionMs: Math.Max(0, currentPositionMs),
                chapterProgressPercent: chapterProgressPercent.ToString(
                    "F4",
                    System.Globalization.CultureInfo.InvariantCulture
                ),
                overallProgressRate: overallProgressRate.ToString(
                    "F4",
                    System.Globalization.CultureInfo.InvariantCulture
                ),
                toneId: Math.Max(0, toneId),
                updatedAtUnixMilliseconds: nowMs
            );

            await ReportOnlineAsync(
                HistoryUpdate.FromAudiobook(
                    novelId: audiobookId.Trim(),
                    audiobookId: toneId > 0 ? string.Empty : safeListenBookId,
                    chapterIndex: safeChapterIndex,
                    toneId: Math.Max(0, toneId),
                    updatedAtUnixMilliseconds: nowMs
                ),
                progress,
                cancellationToken
            );
        }

        if (reportOnline && audiobook is not null)
        {
            await _metadataCache.UpsertAudiobooksAsync([audiobook], cancellationToken);
        }

        await UpsertIndexAsync(
            _audiobookStore,
            PhoenixContentType.Audiobook,
            new StoredHistoryIndex
            {
                Id = audiobookId.Trim(),
                IsLocal = !reportOnline,
                VideoId = chapterId,
                ItemNumber = safeChapterIndex + 1,
                CurrentPositionMs = Math.Max(0, currentPositionMs),
                UpdatedAtUnixMilliseconds = nowMs,
            },
            cancellationToken
        );
    }

    /// <inheritdoc/>
    public async Task<ProgressRecord?> GetAudiobookProgressAsync(
        string listenBookId,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(listenBookId) || !_authService.IsAuthenticated)
        {
            return null;
        }

        try
        {
            return await _apiClient.GetProgressAsync(
                ProgressQuery.FromAudiobook(listenBookId.Trim()),
                cancellationToken
            );
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"查询云端有声书收听进度失败: listenBookId={listenBookId}");
            return null;
        }
    }

    /// <inheritdoc/>
    public Task<HistoryPage<Drama>> GetDramaHistoryAsync(
        int count = 20,
        int offset = 0,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    ) =>
        GetHistoryCoreAsync(
            _dramaStore,
            (o, _, ct) => _apiClient.GetDramaHistoryAsync(offset: o, cancellationToken: ct),
            d => d.Id,
            (ids, force, ct) => _metadataCache.ResolveDramasAsync(ids, force, ct),
            id => new Drama { Id = id },
            count,
            offset,
            forceRefresh,
            cancellationToken
        );

    /// <inheritdoc/>
    public Task<HistoryPage<VideoAlbum>> GetVideoAlbumHistoryAsync(
        int count = 20,
        int offset = 0,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    ) =>
        GetHistoryCoreAsync(
            _videoAlbumStore,
            (o, _, ct) => _apiClient.GetVideoAlbumHistoryAsync(offset: o, cancellationToken: ct),
            a => a.Id,
            (ids, force, ct) => _metadataCache.ResolveVideoAlbumsAsync(ids, force, ct),
            id => new VideoAlbum { Id = id },
            count,
            offset,
            forceRefresh,
            cancellationToken
        );

    /// <inheritdoc/>
    public Task<HistoryPage<ShortVideo>> GetShortVideoHistoryAsync(
        int count = 20,
        int offset = 0,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    ) =>
        GetHistoryCoreAsync(
            _shortVideoStore,
            (o, _, ct) => _apiClient.GetShortVideoHistoryAsync(offset: o, cancellationToken: ct),
            s => s.Id,
            (ids, force, ct) => _metadataCache.ResolveShortVideosAsync(ids, force, ct),
            id => new ShortVideo { Id = id },
            count,
            offset,
            forceRefresh,
            cancellationToken
        );

    /// <inheritdoc/>
    public async Task<HistoryPage<Post>> GetPostHistoryAsync(
        int count = 20,
        int offset = 0,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    )
    {
        int clampedCount = Math.Clamp(count, 1, 50);
        int normalizedOffset = Math.Max(0, offset);

        if (_authService.IsAuthenticated)
        {
            try
            {
                HistoryPage<Post> remotePage = await _apiClient.GetPostHistoryAsync(
                    offset: normalizedOffset,
                    cancellationToken: cancellationToken
                );

                List<Post> posts =
                [
                    .. remotePage
                        .Items.Select(x => x.Target)
                        .Where(p => !string.IsNullOrWhiteSpace(p.Id)),
                ];
                if (posts.Count > 0)
                {
                    await _metadataCache.UpsertPostsAsync(posts, cancellationToken);
                }

                await SyncRemoteIndicesAsync(
                    _postStore,
                    remotePage.Items,
                    x => x.Target.Id,
                    normalizedOffset == 0,
                    cancellationToken
                );

                return remotePage;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.ZLogWarning(ex, $"在线获取图文历史失败，降级使用本地索引.");
            }
        }

        return await GetLocalPagedAsync(
            _postStore,
            isLocal: false,
            ids => _metadataCache.ResolvePostsAsync(ids, forceRefresh, cancellationToken),
            id => new Post { Id = id },
            clampedCount,
            normalizedOffset,
            cancellationToken
        );
    }

    /// <inheritdoc/>
    public async Task<HistoryPage<BookHistoryItem>> GetBookHistoryAsync(
        int count = 20,
        int offset = 0,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    )
    {
        int clampedCount = Math.Clamp(count, 1, 50);
        int normalizedOffset = Math.Max(0, offset);

        if (_authService.IsAuthenticated)
        {
            try
            {
                HistoryPage<BookHistoryItem> remotePage = await _apiClient.GetBookHistoryAsync(
                    offset: normalizedOffset,
                    cancellationToken: cancellationToken
                );

                List<HistoryItem<BookHistoryItem>> rawItems = [.. (remotePage.Items ?? [])];
                List<string> novelIds = [];
                List<string> comicIds = [];
                List<HistoryItem<BookHistoryItem>> novelRemote = [];
                List<HistoryItem<BookHistoryItem>> comicRemote = [];

                foreach (HistoryItem<BookHistoryItem> item in rawItems)
                {
                    if (item.Target.Value is Novel n && !string.IsNullOrWhiteSpace(n.Id))
                    {
                        novelIds.Add(n.Id);
                        novelRemote.Add(item);
                    }
                    else if (item.Target.Value is Comic c && !string.IsNullOrWhiteSpace(c.Id))
                    {
                        comicIds.Add(c.Id);
                        comicRemote.Add(item);
                    }
                }

                Task<IReadOnlyDictionary<string, Novel>> novelTask =
                    novelIds.Count > 0
                        ? _metadataCache.ResolveNovelsAsync(
                            novelIds,
                            forceRefresh,
                            cancellationToken
                        )
                        : Task.FromResult<IReadOnlyDictionary<string, Novel>>(
                            new Dictionary<string, Novel>()
                        );
                Task<IReadOnlyDictionary<string, Comic>> comicTask =
                    comicIds.Count > 0
                        ? _metadataCache.ResolveComicsAsync(
                            comicIds,
                            forceRefresh,
                            cancellationToken
                        )
                        : Task.FromResult<IReadOnlyDictionary<string, Comic>>(
                            new Dictionary<string, Comic>()
                        );

                await Task.WhenAll(novelTask, comicTask);
                IReadOnlyDictionary<string, Novel> novelMap = await novelTask;
                IReadOnlyDictionary<string, Comic> comicMap = await comicTask;

                await SyncRemoteIndicesAsync(
                    _novelStore,
                    novelRemote,
                    x => ((Novel)x.Target.Value).Id,
                    normalizedOffset == 0,
                    cancellationToken,
                    isChapterBased: true
                );
                await SyncRemoteIndicesAsync(
                    _comicStore,
                    comicRemote,
                    x => ((Comic)x.Target.Value).Id,
                    normalizedOffset == 0,
                    cancellationToken,
                    isChapterBased: true
                );

                List<HistoryItem<BookHistoryItem>> hydrated =
                [
                    .. rawItems.Select(item =>
                    {
                        BookHistoryItem target = item.Target.Value switch
                        {
                            Novel n when novelMap.TryGetValue(n.Id, out Novel? full) =>
                                new BookHistoryItem(full),
                            Comic c when comicMap.TryGetValue(c.Id, out Comic? full) =>
                                new BookHistoryItem(full),
                            _ => item.Target,
                        };
                        return CloneHistoryItem(item, target);
                    }),
                ];

                return new HistoryPage<BookHistoryItem>
                {
                    Items = hydrated,
                    NextOffset = remotePage.NextOffset,
                    HasMore = remotePage.HasMore,
                };
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.ZLogWarning(ex, $"在线获取书籍历史失败，降级使用本地索引.");
            }
        }

        IReadOnlyList<StoredHistoryIndex> novelIndices = await _novelStore.GetAllAsync(
            cancellationToken
        );
        IReadOnlyList<StoredHistoryIndex> comicIndices = await _comicStore.GetAllAsync(
            cancellationToken
        );

        List<(StoredHistoryIndex Index, bool IsComic)> all =
        [
            .. novelIndices.Where(x => !x.IsLocal).Select(x => (x, false)),
            .. comicIndices.Where(x => !x.IsLocal).Select(x => (x, true)),
        ];
        all.Sort(
            (a, b) => b.Index.UpdatedAtUnixMilliseconds.CompareTo(a.Index.UpdatedAtUnixMilliseconds)
        );

        List<(StoredHistoryIndex Index, bool IsComic)> slice =
        [
            .. all.Skip(normalizedOffset).Take(clampedCount),
        ];

        List<string> localNovelIds = [.. slice.Where(x => !x.IsComic).Select(x => x.Index.Id)];
        List<string> localComicIds = [.. slice.Where(x => x.IsComic).Select(x => x.Index.Id)];

        IReadOnlyDictionary<string, Novel> localNovelMap =
            localNovelIds.Count > 0
                ? await _metadataCache.ResolveNovelsAsync(
                    localNovelIds,
                    forceRefresh,
                    cancellationToken
                )
                : new Dictionary<string, Novel>();
        IReadOnlyDictionary<string, Comic> localComicMap =
            localComicIds.Count > 0
                ? await _metadataCache.ResolveComicsAsync(
                    localComicIds,
                    forceRefresh,
                    cancellationToken
                )
                : new Dictionary<string, Comic>();

        List<HistoryItem<BookHistoryItem>> resultItems =
        [
            .. slice.Select(pair =>
            {
                BookHistoryItem target = pair.IsComic
                    ? new BookHistoryItem(
                        localComicMap.TryGetValue(pair.Index.Id, out Comic? c)
                            ? c
                            : new Comic { Id = pair.Index.Id }
                    )
                    : new BookHistoryItem(
                        localNovelMap.TryGetValue(pair.Index.Id, out Novel? n)
                            ? n
                            : new Novel { Id = pair.Index.Id }
                    );
                return ToHistoryItem(pair.Index, target, isChapterBased: true);
            }),
        ];

        return new HistoryPage<BookHistoryItem>
        {
            Items = resultItems,
            NextOffset = normalizedOffset + slice.Count,
            HasMore = normalizedOffset + slice.Count < all.Count,
        };
    }

    /// <inheritdoc/>
    public Task<HistoryPage<Audiobook>> GetAudiobookHistoryAsync(
        int count = 20,
        int offset = 0,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    ) =>
        GetHistoryCoreAsync(
            _audiobookStore,
            (o, _, ct) => _apiClient.GetAudiobookHistoryAsync(offset: o, cancellationToken: ct),
            a => a.Id,
            (ids, force, ct) => _metadataCache.ResolveAudiobooksAsync(ids, force, ct),
            id => new Audiobook { Id = id },
            count,
            offset,
            forceRefresh,
            cancellationToken,
            isChapterBased: true
        );

    /// <inheritdoc/>
    public Task<IReadOnlyList<HistoryItem<Drama>>> GetLocalDramaHistoryAsync(
        CancellationToken cancellationToken = default
    ) =>
        GetLocalOnlyAsync(
            _dramaStore,
            ids => _metadataCache.ResolveDramasAsync(ids, false, cancellationToken),
            id => new Drama { Id = id },
            cancellationToken
        );

    /// <inheritdoc/>
    public Task<IReadOnlyList<HistoryItem<VideoAlbum>>> GetLocalVideoAlbumHistoryAsync(
        CancellationToken cancellationToken = default
    ) =>
        GetLocalOnlyAsync(
            _videoAlbumStore,
            ids => _metadataCache.ResolveVideoAlbumsAsync(ids, false, cancellationToken),
            id => new VideoAlbum { Id = id },
            cancellationToken
        );

    /// <inheritdoc/>
    public Task<IReadOnlyList<HistoryItem<ShortVideo>>> GetLocalShortVideoHistoryAsync(
        CancellationToken cancellationToken = default
    ) =>
        GetLocalOnlyAsync(
            _shortVideoStore,
            ids => _metadataCache.ResolveShortVideosAsync(ids, false, cancellationToken),
            id => new ShortVideo { Id = id },
            cancellationToken
        );

    /// <inheritdoc/>
    public Task<IReadOnlyList<HistoryItem<Post>>> GetLocalPostHistoryAsync(
        CancellationToken cancellationToken = default
    ) =>
        GetLocalOnlyAsync(
            _postStore,
            ids => _metadataCache.ResolvePostsAsync(ids, false, cancellationToken),
            id => new Post { Id = id },
            cancellationToken
        );

    /// <inheritdoc/>
    public Task<IReadOnlyList<HistoryItem<Novel>>> GetLocalNovelHistoryAsync(
        CancellationToken cancellationToken = default
    ) =>
        GetLocalOnlyAsync(
            _novelStore,
            ids => _metadataCache.ResolveNovelsAsync(ids, false, cancellationToken),
            id => new Novel { Id = id },
            cancellationToken,
            isChapterBased: true
        );

    /// <inheritdoc/>
    public Task<IReadOnlyList<HistoryItem<Comic>>> GetLocalComicHistoryAsync(
        CancellationToken cancellationToken = default
    ) =>
        GetLocalOnlyAsync(
            _comicStore,
            ids => _metadataCache.ResolveComicsAsync(ids, false, cancellationToken),
            id => new Comic { Id = id },
            cancellationToken,
            isChapterBased: true
        );

    /// <inheritdoc/>
    public Task<IReadOnlyList<HistoryItem<Audiobook>>> GetLocalAudiobookHistoryAsync(
        CancellationToken cancellationToken = default
    ) =>
        GetLocalOnlyAsync(
            _audiobookStore,
            ids => _metadataCache.ResolveAudiobooksAsync(ids, false, cancellationToken),
            id => new Audiobook { Id = id },
            cancellationToken,
            isChapterBased: true
        );

    /// <inheritdoc/>
    public Task DeleteHistoryAsync(
        HistoryDeleteEntry entry,
        bool deleteOnline = true,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(entry);
        return DeleteHistoryBatchAsync([entry], deleteOnline, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task DeleteHistoryBatchAsync(
        IReadOnlyList<HistoryDeleteEntry> entries,
        bool deleteOnline = true,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(entries);
        List<HistoryDeleteEntry> validEntries =
        [
            .. entries.Where(e => e is not null && !string.IsNullOrWhiteSpace(e.TargetId)),
        ];
        if (validEntries.Count == 0)
        {
            return;
        }

        if (deleteOnline)
        {
            try
            {
                await _apiClient.DeleteHistoryAsync(validEntries, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.ZLogWarning(ex, $"批量删除在线历史记录失败: Count={validEntries.Count}");
            }
        }

        bool isLocal = !deleteOnline;
        HashSet<PhoenixContentType> affectedTypes = [];

        foreach (
            IGrouping<PhoenixContentType, HistoryDeleteEntry> group in validEntries.GroupBy(e =>
                e.ContentType
            )
        )
        {
            HashSet<string> ids =
            [
                with(StringComparer.OrdinalIgnoreCase),
                .. group.Select(e => e.TargetId),
            ];
            switch (group.Key)
            {
                case PhoenixContentType.Drama:
                    await RemoveIndicesAsync(_dramaStore, ids, isLocal, cancellationToken);
                    break;
                case PhoenixContentType.VideoAlbum:
                    await RemoveIndicesAsync(_videoAlbumStore, ids, isLocal, cancellationToken);
                    break;
                case PhoenixContentType.ShortVideo:
                    await RemoveIndicesAsync(_shortVideoStore, ids, isLocal, cancellationToken);
                    break;
                case PhoenixContentType.Post:
                    await RemoveIndicesAsync(_postStore, ids, isLocal, cancellationToken);
                    break;
                case PhoenixContentType.Book:
                    await RemoveIndicesAsync(_novelStore, ids, isLocal, cancellationToken);
                    await RemoveIndicesAsync(_comicStore, ids, isLocal, cancellationToken);
                    break;
                case PhoenixContentType.Audiobook:
                    await RemoveIndicesAsync(_audiobookStore, ids, isLocal, cancellationToken);
                    break;
            }

            affectedTypes.Add(group.Key);
        }

        foreach (PhoenixContentType type in affectedTypes)
        {
            HistoryChanged?.Invoke(this, new HistoryChangedEventArgs(type));
        }
    }

    /// <inheritdoc/>
    public async Task ClearHistoryAsync(
        PhoenixContentType contentType = PhoenixContentType.Drama,
        CancellationToken cancellationToken = default
    )
    {
        List<HistoryDeleteEntry> remoteEntries = [];

        switch (contentType)
        {
            case PhoenixContentType.Drama:
                remoteEntries = await CollectAndClearAsync(
                    _dramaStore,
                    idx => HistoryDeleteEntry.FromDrama(idx.Id),
                    cancellationToken
                );
                break;
            case PhoenixContentType.VideoAlbum:
                remoteEntries = await CollectAndClearAsync(
                    _videoAlbumStore,
                    idx => HistoryDeleteEntry.FromVideoAlbum(idx.Id),
                    cancellationToken
                );
                break;
            case PhoenixContentType.ShortVideo:
                remoteEntries = await CollectAndClearAsync(
                    _shortVideoStore,
                    idx =>
                        HistoryDeleteEntry.FromShortVideo(
                            !string.IsNullOrWhiteSpace(idx.VideoId) ? idx.VideoId : idx.Id
                        ),
                    cancellationToken
                );
                break;
            case PhoenixContentType.Post:
                remoteEntries = await CollectAndClearAsync(
                    _postStore,
                    idx => HistoryDeleteEntry.FromPost(idx.Id),
                    cancellationToken
                );
                break;
            case PhoenixContentType.Book:
                remoteEntries.AddRange(
                    await CollectAndClearAsync(
                        _novelStore,
                        idx => HistoryDeleteEntry.FromNovel(idx.Id),
                        cancellationToken
                    )
                );
                remoteEntries.AddRange(
                    await CollectAndClearAsync(
                        _comicStore,
                        idx => HistoryDeleteEntry.FromNovel(idx.Id),
                        cancellationToken
                    )
                );
                break;
            case PhoenixContentType.Audiobook:
                remoteEntries = await CollectAndClearAsync(
                    _audiobookStore,
                    idx => HistoryDeleteEntry.FromAudiobook(idx.Id),
                    cancellationToken
                );
                break;
        }

        if (_authService.IsAuthenticated && remoteEntries.Count > 0)
        {
            try
            {
                await _apiClient.DeleteHistoryAsync(remoteEntries, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.ZLogWarning(ex, $"清空在线历史失败: Type={contentType}");
            }
        }

        HistoryChanged?.Invoke(this, new HistoryChangedEventArgs(contentType));
    }

    private async Task<HistoryPage<TApi>> GetHistoryCoreAsync<TApi>(
        UserScopedJsonStore<StoredHistoryIndex> store,
        Func<int, int, CancellationToken, Task<HistoryPage<TApi>>> remoteFetcher,
        Func<TApi, string> idSelector,
        Func<
            IEnumerable<string>,
            bool,
            CancellationToken,
            Task<IReadOnlyDictionary<string, TApi>>
        > detailResolver,
        Func<string, TApi> stubFactory,
        int count,
        int offset,
        bool forceRefresh,
        CancellationToken cancellationToken,
        bool isChapterBased = false
    )
        where TApi : class
    {
        int clampedCount = Math.Clamp(count, 1, 50);
        int normalizedOffset = Math.Max(0, offset);

        if (_authService.IsAuthenticated)
        {
            try
            {
                HistoryPage<TApi> remotePage = await remoteFetcher(
                    normalizedOffset,
                    clampedCount,
                    cancellationToken
                );

                List<HistoryItem<TApi>> rawItems = [.. (remotePage.Items ?? [])];
                List<string> ids =
                [
                    .. rawItems
                        .Select(x => idSelector(x.Target))
                        .Where(id => !string.IsNullOrWhiteSpace(id))
                        .Distinct(StringComparer.OrdinalIgnoreCase),
                ];

                IReadOnlyDictionary<string, TApi> resolved =
                    ids.Count > 0
                        ? await detailResolver(ids, forceRefresh, cancellationToken)
                        : new Dictionary<string, TApi>();

                await SyncRemoteIndicesAsync(
                    store,
                    rawItems,
                    x => idSelector(x.Target),
                    normalizedOffset == 0,
                    cancellationToken,
                    isChapterBased
                );

                List<HistoryItem<TApi>> hydrated =
                [
                    .. rawItems.Select(item =>
                    {
                        string id = idSelector(item.Target);
                        TApi target =
                            !string.IsNullOrWhiteSpace(id)
                            && resolved.TryGetValue(id, out TApi? full)
                                ? full
                                : item.Target;
                        return CloneHistoryItem(item, target);
                    }),
                ];

                return new HistoryPage<TApi>
                {
                    Items = hydrated,
                    NextOffset = remotePage.NextOffset,
                    HasMore = remotePage.HasMore,
                };
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.ZLogWarning(
                    ex,
                    $"在线获取 {typeof(TApi).Name} 历史失败，降级使用本地索引."
                );
            }
        }

        return await GetLocalPagedAsync(
            store,
            isLocal: false,
            ids => detailResolver(ids, forceRefresh, cancellationToken),
            stubFactory,
            clampedCount,
            normalizedOffset,
            cancellationToken,
            isChapterBased
        );
    }

    private static async Task<HistoryPage<TApi>> GetLocalPagedAsync<TApi>(
        UserScopedJsonStore<StoredHistoryIndex> store,
        bool isLocal,
        Func<IEnumerable<string>, Task<IReadOnlyDictionary<string, TApi>>> resolver,
        Func<string, TApi> stubFactory,
        int count,
        int offset,
        CancellationToken ct,
        bool isChapterBased = false
    )
        where TApi : class
    {
        IReadOnlyList<StoredHistoryIndex> all = await store.GetAllAsync(ct);
        List<StoredHistoryIndex> filtered =
        [
            .. all.Where(x => x.IsLocal == isLocal)
                .OrderByDescending(x => x.UpdatedAtUnixMilliseconds),
        ];
        List<StoredHistoryIndex> slice = [.. filtered.Skip(offset).Take(count)];
        if (slice.Count == 0)
        {
            return new HistoryPage<TApi>
            {
                Items = [],
                NextOffset = offset,
                HasMore = false,
            };
        }

        IReadOnlyDictionary<string, TApi> map = await resolver(slice.Select(x => x.Id));
        List<HistoryItem<TApi>> items =
        [
            .. slice.Select(idx =>
                ToHistoryItem(
                    idx,
                    map.TryGetValue(idx.Id, out TApi? v) ? v : stubFactory(idx.Id),
                    isChapterBased
                )
            ),
        ];

        return new HistoryPage<TApi>
        {
            Items = items,
            NextOffset = offset + slice.Count,
            HasMore = offset + slice.Count < filtered.Count,
        };
    }

    private static async Task<IReadOnlyList<HistoryItem<TApi>>> GetLocalOnlyAsync<TApi>(
        UserScopedJsonStore<StoredHistoryIndex> store,
        Func<IEnumerable<string>, Task<IReadOnlyDictionary<string, TApi>>> resolver,
        Func<string, TApi> stubFactory,
        CancellationToken ct,
        bool isChapterBased = false
    )
        where TApi : class
    {
        IReadOnlyList<StoredHistoryIndex> all = await store.GetAllAsync(ct);
        List<StoredHistoryIndex> locals =
        [
            .. all.Where(x => x.IsLocal).OrderByDescending(x => x.UpdatedAtUnixMilliseconds),
        ];
        if (locals.Count == 0)
        {
            return [];
        }

        IReadOnlyDictionary<string, TApi> map = await resolver(locals.Select(x => x.Id));
        return
        [
            .. locals.Select(idx =>
                ToHistoryItem(
                    idx,
                    map.TryGetValue(idx.Id, out TApi? v) ? v : stubFactory(idx.Id),
                    isChapterBased
                )
            ),
        ];
    }

    private static Task SyncRemoteIndicesAsync<TApi>(
        UserScopedJsonStore<StoredHistoryIndex> store,
        IReadOnlyList<HistoryItem<TApi>> remoteItems,
        Func<HistoryItem<TApi>, string> idSelector,
        bool replaceOnlineEntries,
        CancellationToken ct,
        bool isChapterBased = false
    ) =>
        store.MutateAsync(
            (items, _) =>
            {
                if (replaceOnlineEntries)
                {
                    items.RemoveAll(x => !x.IsLocal);
                }

                bool changed = replaceOnlineEntries;
                foreach (HistoryItem<TApi> remote in remoteItems)
                {
                    string id = idSelector(remote);
                    if (string.IsNullOrWhiteSpace(id))
                    {
                        continue;
                    }

                    StoredHistoryIndex entry = new()
                    {
                        Id = id,
                        IsLocal = false,
                        VideoId = remote.VideoId,
                        ItemNumber = isChapterBased
                            ? Math.Max(0, remote.ChapterIndex) + 1
                            : remote.EpisodeNumber,
                        CurrentPositionMs = remote.CurrentPositionMs,
                        DurationMs = remote.DurationMs,
                        UpdatedAtUnixMilliseconds = remote.UpdatedAtUnixMilliseconds,
                    };

                    int idx = items.FindIndex(x =>
                        !x.IsLocal && string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase)
                    );
                    if (idx >= 0)
                    {
                        items[idx] = entry;
                    }
                    else
                    {
                        items.Add(entry);
                    }
                    changed = true;
                }

                return changed;
            },
            ct
        );

    private async Task UpsertIndexAsync(
        UserScopedJsonStore<StoredHistoryIndex> store,
        PhoenixContentType contentType,
        StoredHistoryIndex entry,
        CancellationToken ct
    )
    {
        await store.MutateAsync(
            (items, _) =>
            {
                items.RemoveAll(x =>
                    x.IsLocal == entry.IsLocal
                    && string.Equals(x.Id, entry.Id, StringComparison.OrdinalIgnoreCase)
                );
                items.Insert(0, entry);
                return true;
            },
            ct
        );

        HistoryChanged?.Invoke(this, new HistoryChangedEventArgs(contentType));
    }

    private static Task RemoveIndicesAsync(
        UserScopedJsonStore<StoredHistoryIndex> store,
        HashSet<string> ids,
        bool? isLocal,
        CancellationToken ct
    ) =>
        store.MutateAsync(
            (items, _) =>
                items.RemoveAll(x =>
                    (isLocal is null || x.IsLocal == isLocal.Value) && ids.Contains(x.Id)
                ) > 0,
            ct
        );

    private static async Task<List<HistoryDeleteEntry>> CollectAndClearAsync(
        UserScopedJsonStore<StoredHistoryIndex> store,
        Func<StoredHistoryIndex, HistoryDeleteEntry> toDeleteEntry,
        CancellationToken ct
    )
    {
        IReadOnlyList<StoredHistoryIndex> all = await store.GetAllAsync(ct);
        List<HistoryDeleteEntry> remoteEntries =
        [
            .. all.Where(x => !x.IsLocal).Select(toDeleteEntry),
        ];
        await store.ReplaceAllAsync([], ct);
        return remoteEntries;
    }

    private async Task ReportOnlineAsync(
        HistoryUpdate historyUpdate,
        ProgressUpdate? progressUpdate,
        CancellationToken cancellationToken
    )
    {
        if (!_authService.IsAuthenticated)
        {
            return;
        }

        try
        {
            await _apiClient.ReportHistoryAsync(historyUpdate, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(
                ex,
                $"上报历史记录失败: Type={historyUpdate.ContentType}, TargetId={historyUpdate.TargetId}"
            );
        }

        if (progressUpdate is not null)
        {
            try
            {
                await _apiClient.ReportProgressAsync(progressUpdate, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.ZLogWarning(
                    ex,
                    $"上报精细播放进度失败: Type={progressUpdate.ContentType}, TargetId={progressUpdate.TargetId}"
                );
            }
        }
    }

    private static HistoryItem<TApi> ToHistoryItem<TApi>(
        StoredHistoryIndex idx,
        TApi target,
        bool isChapterBased = false
    ) =>
        new()
        {
            Id = idx.Id,
            Target = target,
            VideoId = idx.VideoId,
            EpisodeNumber = isChapterBased ? 0 : idx.ItemNumber,
            ChapterIndex = isChapterBased ? Math.Max(0, idx.ItemNumber - 1) : 0,
            CurrentPositionMs = idx.CurrentPositionMs,
            AccumulatedPlayTimeMs = idx.CurrentPositionMs,
            DurationMs = idx.DurationMs,
            UpdatedAtUnixMilliseconds = idx.UpdatedAtUnixMilliseconds,
        };

    private static HistoryItem<TApi> CloneHistoryItem<TApi>(
        HistoryItem<TApi> source,
        TApi newTarget
    ) =>
        new()
        {
            Id = source.Id,
            Target = newTarget,
            VideoId = source.VideoId,
            EpisodeNumber = source.EpisodeNumber,
            ChapterIndex = source.ChapterIndex,
            CurrentPositionMs = source.CurrentPositionMs,
            AccumulatedPlayTimeMs = source.AccumulatedPlayTimeMs,
            DurationMs = source.DurationMs,
            UpdatedAtUnixMilliseconds = source.UpdatedAtUnixMilliseconds,
        };
}
