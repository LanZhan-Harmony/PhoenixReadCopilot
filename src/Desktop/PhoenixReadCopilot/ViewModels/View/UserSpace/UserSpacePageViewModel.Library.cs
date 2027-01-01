using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Download;
using PhoenixReadCopilot.Helpers;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.ViewModels.Items;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 用户空间视图模型（个人库：历史、收藏、稍后再看与点赞 6/7 路内容加载）.
/// </summary>
internal sealed partial class UserSpacePageViewModel
{
    private async Task LoadHistoryDataAsync(
        UserSpaceSubTabItemViewModel? subTab,
        long requestId,
        CancellationToken ct
    )
    {
        PhoenixContentType contentType = subTab?.Value is PhoenixContentType t
            ? t
            : PhoenixContentType.Drama;

        switch (contentType)
        {
            case PhoenixContentType.Drama:
            {
                bool isFirstPage = _offset == 0;
                HistoryPage<Drama> page = await _historyService.GetDramaHistoryAsync(
                    30,
                    _offset,
                    _isForceRefresh,
                    ct
                );
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                List<(HistoryItem<Drama> Item, bool IsLocal)> combined =
                [
                    .. page.Items.Select(x => (x, false)),
                ];
                if (isFirstPage)
                {
                    IReadOnlyList<HistoryItem<Drama>> localHistory =
                        await _historyService.GetLocalDramaHistoryAsync(ct);
                    if (requestId != _currentRequestId || ct.IsCancellationRequested)
                    {
                        return;
                    }

                    combined.AddRange(localHistory.Select(x => (x, true)));
                    combined.Sort(
                        (a, b) =>
                            b.Item.UpdatedAtUnixMilliseconds.CompareTo(
                                a.Item.UpdatedAtUnixMilliseconds
                            )
                    );
                }

                Dictionary<string, LocalLibraryEntry> localMap = [];
                if (combined.Any(x => x.IsLocal))
                {
                    IReadOnlyList<LocalLibraryEntry> localEntries =
                        await _downloadService.GetDownloadedLibraryAsync(MediaType.Drama, ct);
                    localMap = localEntries.ToDictionary(
                        e => e.Metadata.MediaId,
                        StringComparer.Ordinal
                    );
                }

                foreach ((HistoryItem<Drama> item, bool isLocal) in combined)
                {
                    LocalLibraryEntry? localEntry = null;
                    if (isLocal)
                    {
                        localMap.TryGetValue(item.Target.Id, out localEntry);
                    }

                    Drama displayDrama = ResolveLocalDramaDisplay(item.Target, localEntry);
                    string? progressText = HistoryProgressFormatter.FormatEpisode(
                        item.EpisodeNumber,
                        displayDrama.EpisodeCount,
                        displayDrama.Status
                    );

                    Dramas.Add(
                        new DramaItemViewModel(displayDrama)
                        {
                            LocalEntry = localEntry,
                            IsLocalOverride = isLocal,
                            InitialVideoId = string.IsNullOrEmpty(item.VideoId)
                                ? null
                                : item.VideoId,
                            InitialPositionMs =
                                item.CurrentPositionMs > 0 ? item.CurrentPositionMs : null,
                            ProgressText = progressText,
                            HideScore = true,
                            LastWatchedText = HistoryProgressFormatter.FormatLastWatched(
                                item.UpdatedAtUnixMilliseconds
                            ),
                        }
                    );
                }

                _offset = page.NextOffset;
                HasMore = page.HasMore;
                break;
            }
            case PhoenixContentType.VideoAlbum:
            {
                bool isFirstPage = _offset == 0;
                HistoryPage<VideoAlbum> page = await _historyService.GetVideoAlbumHistoryAsync(
                    30,
                    _offset,
                    _isForceRefresh,
                    ct
                );
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                List<(HistoryItem<VideoAlbum> Item, bool IsLocal)> combined =
                [
                    .. page.Items.Select(x => (x, false)),
                ];
                if (isFirstPage)
                {
                    IReadOnlyList<HistoryItem<VideoAlbum>> localHistory =
                        await _historyService.GetLocalVideoAlbumHistoryAsync(ct);
                    if (requestId != _currentRequestId || ct.IsCancellationRequested)
                    {
                        return;
                    }

                    combined.AddRange(localHistory.Select(x => (x, true)));
                    combined.Sort(
                        (a, b) =>
                            b.Item.UpdatedAtUnixMilliseconds.CompareTo(
                                a.Item.UpdatedAtUnixMilliseconds
                            )
                    );
                }

                Dictionary<string, LocalLibraryEntry> localMap = [];
                if (combined.Any(x => x.IsLocal))
                {
                    IReadOnlyList<LocalLibraryEntry> localEntries =
                        await _downloadService.GetDownloadedLibraryAsync(MediaType.VideoAlbum, ct);
                    localMap = localEntries.ToDictionary(
                        e => e.Metadata.MediaId,
                        StringComparer.Ordinal
                    );
                }

                foreach ((HistoryItem<VideoAlbum> item, bool isLocal) in combined)
                {
                    LocalLibraryEntry? localEntry = null;
                    if (isLocal)
                    {
                        localMap.TryGetValue(item.Target.Id, out localEntry);
                    }

                    VideoAlbums.Add(
                        new UserVideoAlbumItemViewModel(
                            item.Target,
                            item.VideoId,
                            item.CurrentPositionMs > 0 ? item.CurrentPositionMs : null,
                            item.EpisodeNumber,
                            localEntry
                        )
                        {
                            LastWatchedText = HistoryProgressFormatter.FormatLastWatched(
                                item.UpdatedAtUnixMilliseconds
                            ),
                        }
                    );
                }

                _offset = page.NextOffset;
                HasMore = page.HasMore;
                break;
            }
            case PhoenixContentType.ShortVideo:
            {
                bool isFirstPage = _offset == 0;
                HistoryPage<ShortVideo> page = await _historyService.GetShortVideoHistoryAsync(
                    30,
                    _offset,
                    _isForceRefresh,
                    ct
                );
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                List<(HistoryItem<ShortVideo> Item, bool IsLocal)> combined =
                [
                    .. page.Items.Select(x => (x, false)),
                ];
                if (isFirstPage)
                {
                    IReadOnlyList<HistoryItem<ShortVideo>> localHistory =
                        await _historyService.GetLocalShortVideoHistoryAsync(ct);
                    if (requestId != _currentRequestId || ct.IsCancellationRequested)
                    {
                        return;
                    }

                    combined.AddRange(localHistory.Select(x => (x, true)));
                    combined.Sort(
                        (a, b) =>
                            b.Item.UpdatedAtUnixMilliseconds.CompareTo(
                                a.Item.UpdatedAtUnixMilliseconds
                            )
                    );
                }

                Dictionary<string, LocalLibraryEntry> localMap = [];
                if (combined.Any(x => x.IsLocal))
                {
                    IReadOnlyList<LocalLibraryEntry> localEntries =
                        await _downloadService.GetDownloadedLibraryAsync(MediaType.ShortVideo, ct);
                    localMap = localEntries.ToDictionary(
                        e => e.Metadata.MediaId,
                        StringComparer.Ordinal
                    );
                }

                foreach ((HistoryItem<ShortVideo> item, bool isLocal) in combined)
                {
                    LocalLibraryEntry? localEntry = null;
                    if (isLocal)
                    {
                        localMap.TryGetValue(item.Target.Id, out localEntry);
                    }

                    ShortVideos.Add(
                        new UserShortVideoItemViewModel(
                            item.Target,
                            item.CurrentPositionMs > 0 ? item.CurrentPositionMs : null,
                            localEntry,
                            localEntry is null ? BuildShortVideoPlaylist : null
                        )
                        {
                            LastWatchedText = HistoryProgressFormatter.FormatLastWatched(
                                item.UpdatedAtUnixMilliseconds
                            ),
                        }
                    );
                }

                _offset = page.NextOffset;
                HasMore = page.HasMore;
                break;
            }
            case PhoenixContentType.Post:
            {
                bool isFirstPage = _offset == 0;
                HistoryPage<Post> page = await _historyService.GetPostHistoryAsync(
                    30,
                    _offset,
                    _isForceRefresh,
                    ct
                );
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                List<(HistoryItem<Post> Item, bool IsLocal)> combined =
                [
                    .. page.Items.Select(x => (x, false)),
                ];
                if (isFirstPage)
                {
                    IReadOnlyList<HistoryItem<Post>> localHistory =
                        await _historyService.GetLocalPostHistoryAsync(ct);
                    if (requestId != _currentRequestId || ct.IsCancellationRequested)
                    {
                        return;
                    }

                    combined.AddRange(localHistory.Select(x => (x, true)));
                    combined.Sort(
                        (a, b) =>
                            b.Item.UpdatedAtUnixMilliseconds.CompareTo(
                                a.Item.UpdatedAtUnixMilliseconds
                            )
                    );
                }

                Dictionary<string, LocalLibraryEntry> localMap = [];
                if (combined.Any(x => x.IsLocal))
                {
                    IReadOnlyList<LocalLibraryEntry> localEntries =
                        await _downloadService.GetDownloadedLibraryAsync(MediaType.Post, ct);
                    localMap = localEntries.ToDictionary(
                        e => e.Metadata.MediaId,
                        StringComparer.Ordinal
                    );
                }

                foreach ((HistoryItem<Post> item, bool isLocal) in combined)
                {
                    LocalLibraryEntry? localEntry = null;
                    if (isLocal)
                    {
                        localMap.TryGetValue(item.Target.Id, out localEntry);
                    }

                    Posts.Add(
                        new UserPostItemViewModel(item.Target, localEntry)
                        {
                            LastWatchedText = HistoryProgressFormatter.FormatLastWatched(
                                item.UpdatedAtUnixMilliseconds
                            ),
                        }
                    );
                }

                _offset = page.NextOffset;
                HasMore = page.HasMore;
                break;
            }
            case PhoenixContentType.Book:
            {
                bool isFirstPage = _offset == 0;
                HistoryPage<BookHistoryItem> page = await _historyService.GetBookHistoryAsync(
                    30,
                    _offset,
                    _isForceRefresh,
                    ct
                );
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                List<(HistoryItem<BookHistoryItem> Item, bool IsLocal)> combined =
                [
                    .. page.Items.Select(x => (x, false)),
                ];
                if (isFirstPage)
                {
                    IReadOnlyList<HistoryItem<Novel>> localNovelHistory =
                        await _historyService.GetLocalNovelHistoryAsync(ct);
                    IReadOnlyList<HistoryItem<Comic>> localComicHistory =
                        await _historyService.GetLocalComicHistoryAsync(ct);
                    if (requestId != _currentRequestId || ct.IsCancellationRequested)
                    {
                        return;
                    }

                    combined.AddRange(
                        localNovelHistory.Select(x =>
                            (
                                new HistoryItem<BookHistoryItem>
                                {
                                    Target = new BookHistoryItem(x.Target),
                                    VideoId = x.VideoId,
                                    EpisodeNumber = x.EpisodeNumber,
                                    ChapterIndex = x.ChapterIndex,
                                    CurrentPositionMs = x.CurrentPositionMs,
                                    DurationMs = x.DurationMs,
                                    UpdatedAtUnixMilliseconds = x.UpdatedAtUnixMilliseconds,
                                },
                                true
                            )
                        )
                    );
                    combined.AddRange(
                        localComicHistory.Select(x =>
                            (
                                new HistoryItem<BookHistoryItem>
                                {
                                    Target = new BookHistoryItem(x.Target),
                                    VideoId = x.VideoId,
                                    EpisodeNumber = x.EpisodeNumber,
                                    ChapterIndex = x.ChapterIndex,
                                    CurrentPositionMs = x.CurrentPositionMs,
                                    DurationMs = x.DurationMs,
                                    UpdatedAtUnixMilliseconds = x.UpdatedAtUnixMilliseconds,
                                },
                                true
                            )
                        )
                    );
                    combined.Sort(
                        (a, b) =>
                            b.Item.UpdatedAtUnixMilliseconds.CompareTo(
                                a.Item.UpdatedAtUnixMilliseconds
                            )
                    );
                }

                Dictionary<string, LocalLibraryEntry> localNovelMap = [];
                Dictionary<string, LocalLibraryEntry> localComicMap = [];
                if (combined.Any(x => x.IsLocal && x.Item.Target.Value is Novel))
                {
                    IReadOnlyList<LocalLibraryEntry> localEntries =
                        await _downloadService.GetDownloadedLibraryAsync(MediaType.Novel, ct);
                    localNovelMap = localEntries.ToDictionary(
                        e => e.Metadata.MediaId,
                        StringComparer.Ordinal
                    );
                }

                if (combined.Any(x => x.IsLocal && x.Item.Target.Value is Comic))
                {
                    IReadOnlyList<LocalLibraryEntry> localEntries =
                        await _downloadService.GetDownloadedLibraryAsync(MediaType.Comic, ct);
                    localComicMap = localEntries.ToDictionary(
                        e => e.Metadata.MediaId,
                        StringComparer.Ordinal
                    );
                }

                foreach ((HistoryItem<BookHistoryItem> item, bool isLocal) in combined)
                {
                    int? ep = Math.Max(0, item.ChapterIndex) + 1;
                    string? lastWatched = HistoryProgressFormatter.FormatLastWatched(
                        item.UpdatedAtUnixMilliseconds
                    );
                    if (item.Target.Value is Novel novel)
                    {
                        LocalLibraryEntry? localEntry = null;
                        if (isLocal)
                        {
                            localNovelMap.TryGetValue(novel.Id, out localEntry);
                        }

                        Novel displayNovel = ResolveLocalNovelDisplay(novel, localEntry);
                        Books.Add(
                            new UserBookItemViewModel(
                                displayNovel,
                                ep,
                                hideScore: true,
                                localEntry: localEntry
                            )
                            {
                                LastWatchedText = lastWatched,
                            }
                        );
                    }
                    else if (item.Target.Value is Comic comic)
                    {
                        LocalLibraryEntry? localEntry = null;
                        if (isLocal)
                        {
                            localComicMap.TryGetValue(comic.Id, out localEntry);
                        }

                        Comic displayComic = ResolveLocalComicDisplay(comic, localEntry);
                        Books.Add(
                            new UserBookItemViewModel(
                                displayComic,
                                ep,
                                hideScore: true,
                                localEntry: localEntry
                            )
                            {
                                LastWatchedText = lastWatched,
                            }
                        );
                    }
                }

                _offset = page.NextOffset;
                HasMore = page.HasMore;
                break;
            }
            case PhoenixContentType.Audiobook:
            {
                List<(HistoryItem<Audiobook> Item, bool IsLocal)> combined = [];
                if (_offset == 0)
                {
                    IReadOnlyList<HistoryItem<Audiobook>> localHistory =
                        await _historyService.GetLocalAudiobookHistoryAsync(ct);
                    if (requestId != _currentRequestId || ct.IsCancellationRequested)
                    {
                        return;
                    }

                    combined.AddRange(localHistory.Select(x => (x, true)));
                }

                HistoryPage<Audiobook> page = await _historyService.GetAudiobookHistoryAsync(
                    30,
                    _offset,
                    _isForceRefresh,
                    ct
                );
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                combined.AddRange(page.Items.Select(x => (x, false)));
                combined.Sort(
                    (a, b) =>
                        b.Item.UpdatedAtUnixMilliseconds.CompareTo(a.Item.UpdatedAtUnixMilliseconds)
                );

                Dictionary<string, LocalLibraryEntry> localAudioMap = [];
                if (combined.Any(x => x.IsLocal))
                {
                    IReadOnlyList<LocalLibraryEntry> localEntries =
                        await _downloadService.GetDownloadedLibraryAsync(MediaType.Audiobook, ct);
                    localAudioMap = localEntries.ToDictionary(
                        e => e.Metadata.MediaId,
                        StringComparer.Ordinal
                    );
                }

                foreach ((HistoryItem<Audiobook> item, bool isLocal) in combined)
                {
                    LocalLibraryEntry? localEntry = null;
                    if (isLocal)
                    {
                        localAudioMap.TryGetValue(item.Target.Id, out localEntry);
                    }

                    Audiobook display = ResolveLocalAudiobookDisplay(item.Target, localEntry);
                    Audiobooks.Add(
                        new UserAudiobookItemViewModel(
                            display,
                            Math.Max(0, item.ChapterIndex) + 1,
                            hideScore: true,
                            localEntry: localEntry
                        )
                        {
                            LastWatchedText = HistoryProgressFormatter.FormatLastWatched(
                                item.UpdatedAtUnixMilliseconds
                            ),
                        }
                    );
                }

                _offset = page.NextOffset;
                HasMore = page.HasMore;
                break;
            }
        }
    }

    private async Task LoadFavoriteDataAsync(
        UserSpaceSubTabItemViewModel? subTab,
        long requestId,
        CancellationToken ct
    )
    {
        if (!IsMe)
        {
            DramaPage page = await _userService.GetUserFavoritesAsync(
                _userId,
                count: 30,
                offset: _offset,
                cancellationToken: ct
            );
            if (requestId != _currentRequestId || ct.IsCancellationRequested)
            {
                return;
            }

            foreach (Drama item in page.Items)
            {
                Dramas.Add(new DramaItemViewModel(item));
            }

            _offset = page.NextOffset;
            HasMore = page.HasMore;
            return;
        }

        PhoenixContentType contentType = subTab?.Value is PhoenixContentType t
            ? t
            : PhoenixContentType.Drama;

        switch (contentType)
        {
            case PhoenixContentType.Drama:
            {
                IReadOnlyList<Drama> items = await _favoriteService.GetDramaFavoritesAsync(
                    _isForceRefresh,
                    ct
                );
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (Drama item in items)
                {
                    Dramas.Add(new DramaItemViewModel(item));
                }

                HasMore = false;
                break;
            }
            case PhoenixContentType.VideoAlbum:
            {
                IReadOnlyList<VideoAlbum> items =
                    await _favoriteService.GetVideoAlbumFavoritesAsync(_isForceRefresh, ct);
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (VideoAlbum item in items)
                {
                    VideoAlbums.Add(new UserVideoAlbumItemViewModel(item));
                }

                HasMore = false;
                break;
            }
            case PhoenixContentType.ShortVideo:
            {
                IReadOnlyList<ShortVideo> items =
                    await _favoriteService.GetShortVideoFavoritesAsync(_isForceRefresh, ct);
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (ShortVideo item in items)
                {
                    ShortVideos.Add(
                        new UserShortVideoItemViewModel(
                            item,
                            getPlaylistVideos: BuildShortVideoPlaylist
                        )
                    );
                }

                HasMore = false;
                break;
            }
            case PhoenixContentType.Post:
            {
                PostFavoritePage page = await _favoriteService.GetPostFavoritesAsync(
                    _offset,
                    30,
                    _isForceRefresh,
                    ct
                );
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (Post item in page.Items)
                {
                    Posts.Add(new UserPostItemViewModel(item));
                }

                _offset = page.NextOffset;
                HasMore = page.HasMore;
                break;
            }
            case PhoenixContentType.Book:
            {
                Task<IReadOnlyList<Novel>> novelTask = _favoriteService.GetNovelFavoritesAsync(
                    _isForceRefresh,
                    ct
                );
                Task<IReadOnlyList<Comic>> comicTask = _favoriteService.GetComicFavoritesAsync(
                    _isForceRefresh,
                    ct
                );
                await Task.WhenAll(novelTask, comicTask);
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (Novel item in await novelTask)
                {
                    Books.Add(new UserBookItemViewModel(item));
                }

                foreach (Comic item in await comicTask)
                {
                    Books.Add(new UserBookItemViewModel(item));
                }

                HasMore = false;
                break;
            }
            case PhoenixContentType.Audiobook:
            {
                IReadOnlyList<Audiobook> items = await _favoriteService.GetAudiobookFavoritesAsync(
                    _isForceRefresh,
                    ct
                );
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (Audiobook item in items)
                {
                    Audiobooks.Add(new UserAudiobookItemViewModel(item));
                }

                HasMore = false;
                break;
            }
        }
    }

    private async Task LoadViewLaterDataAsync(
        UserSpaceSubTabItemViewModel? subTab,
        long requestId,
        CancellationToken ct
    )
    {
        ViewLaterType type = subTab?.Value is ViewLaterType vlType ? vlType : ViewLaterType.Drama;

        switch (type)
        {
            case ViewLaterType.Drama:
            {
                IReadOnlyList<Drama> items = await _viewLaterService.GetItemsAsync<Drama>(type, ct);
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (Drama item in items)
                {
                    Dramas.Add(new DramaItemViewModel(item));
                }
                break;
            }
            case ViewLaterType.VideoAlbum:
            {
                IReadOnlyList<VideoAlbum> items = await _viewLaterService.GetItemsAsync<VideoAlbum>(
                    type,
                    ct
                );
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (VideoAlbum item in items)
                {
                    VideoAlbums.Add(new UserVideoAlbumItemViewModel(item));
                }
                break;
            }
            case ViewLaterType.ShortVideo:
            {
                IReadOnlyList<ShortVideo> items = await _viewLaterService.GetItemsAsync<ShortVideo>(
                    type,
                    ct
                );
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (ShortVideo item in items)
                {
                    ShortVideos.Add(
                        new UserShortVideoItemViewModel(
                            item,
                            getPlaylistVideos: BuildShortVideoPlaylist
                        )
                    );
                }
                break;
            }
            case ViewLaterType.Post:
            {
                IReadOnlyList<Post> items = await _viewLaterService.GetItemsAsync<Post>(type, ct);
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (Post item in items)
                {
                    Posts.Add(new UserPostItemViewModel(item));
                }
                break;
            }
            case ViewLaterType.Book:
            {
                IReadOnlyList<BookHistoryItem> items =
                    await _viewLaterService.GetItemsAsync<BookHistoryItem>(type, ct);
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (BookHistoryItem item in items)
                {
                    switch (item.Value)
                    {
                        case Novel n:
                            Books.Add(new UserBookItemViewModel(n));
                            break;
                        case Comic c:
                            Books.Add(new UserBookItemViewModel(c));
                            break;
                    }
                }
                break;
            }
            case ViewLaterType.Audiobook:
            {
                IReadOnlyList<Audiobook> items = await _viewLaterService.GetItemsAsync<Audiobook>(
                    type,
                    ct
                );
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (Audiobook item in items)
                {
                    Audiobooks.Add(new UserAudiobookItemViewModel(item));
                }
                break;
            }
        }

        HasMore = false;
    }

    private async Task LoadLikesDataAsync(
        UserSpaceSubTabItemViewModel? subTab,
        long requestId,
        CancellationToken ct
    )
    {
        LikeType type = subTab?.Value is LikeType lt ? lt : LikeType.Drama;

        if (!IsMe || _authService.IsAuthenticated)
        {
            LikePage page = IsMe
                ? await _likeService.GetLikesAsync(
                    count: 30,
                    offset: _offset,
                    forceRefresh: _isForceRefresh,
                    cancellationToken: ct
                )
                : await _userService.GetUserLikesAsync(
                    _userId,
                    count: 30,
                    offset: _offset,
                    cancellationToken: ct
                );
            if (requestId != _currentRequestId || ct.IsCancellationRequested)
            {
                return;
            }

            foreach (LikeItem item in page.Items ?? [])
            {
                switch (type)
                {
                    case LikeType.Drama when item.Target.Value is Drama drama:
                        Dramas.Add(
                            new DramaItemViewModel(drama)
                            {
                                InitialVideoId = string.IsNullOrEmpty(item.VideoId)
                                    ? null
                                    : item.VideoId,
                            }
                        );
                        break;
                    case LikeType.VideoAlbum when item.Target.Value is VideoAlbum album:
                        VideoAlbums.Add(
                            new UserVideoAlbumItemViewModel(
                                album,
                                string.IsNullOrEmpty(item.VideoId) ? null : item.VideoId,
                                episodeNumber: item.Episode > 0 ? item.Episode : null
                            )
                        );
                        break;
                    case LikeType.ShortVideo when item.Target.Value is ShortVideo sv:
                        ShortVideos.Add(
                            new UserShortVideoItemViewModel(
                                sv,
                                getPlaylistVideos: BuildShortVideoPlaylist
                            )
                        );
                        break;
                    case LikeType.Post when item.Target.Value is Post post:
                        Posts.Add(new UserPostItemViewModel(post));
                        break;
                }
            }

            _offset = page.NextOffset;
            HasMore = page.HasMore;
            return;
        }

        switch (type)
        {
            case LikeType.Drama:
            {
                LikePage page = await _likeService.GetLikesAsync(
                    count: 30,
                    offset: _offset,
                    forceRefresh: _isForceRefresh,
                    cancellationToken: ct
                );
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (LikeItem item in page.Items ?? [])
                {
                    if (item.Target.Value is Drama drama)
                    {
                        Dramas.Add(
                            new DramaItemViewModel(drama)
                            {
                                InitialVideoId = string.IsNullOrEmpty(item.VideoId)
                                    ? null
                                    : item.VideoId,
                            }
                        );
                    }
                }

                _offset = page.NextOffset;
                HasMore = page.HasMore;
                break;
            }
            case LikeType.VideoAlbum:
            {
                IReadOnlyList<VideoAlbum> items = await _likeService.GetLikedItemsAsync<VideoAlbum>(
                    type,
                    _isForceRefresh,
                    ct
                );
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (VideoAlbum item in items)
                {
                    VideoAlbums.Add(new UserVideoAlbumItemViewModel(item));
                }
                HasMore = false;
                break;
            }
            case LikeType.ShortVideo:
            {
                IReadOnlyList<ShortVideo> items = await _likeService.GetLikedItemsAsync<ShortVideo>(
                    type,
                    _isForceRefresh,
                    ct
                );
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (ShortVideo item in items)
                {
                    ShortVideos.Add(
                        new UserShortVideoItemViewModel(
                            item,
                            getPlaylistVideos: BuildShortVideoPlaylist
                        )
                    );
                }
                HasMore = false;
                break;
            }
            case LikeType.Post:
            {
                IReadOnlyList<Post> items = await _likeService.GetLikedItemsAsync<Post>(
                    type,
                    _isForceRefresh,
                    ct
                );
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (Post item in items)
                {
                    Posts.Add(new UserPostItemViewModel(item));
                }
                HasMore = false;
                break;
            }
        }
    }

    private async Task LoadDownloadsDataAsync(
        UserSpaceSubTabItemViewModel? subTab,
        long requestId,
        CancellationToken ct
    )
    {
        DownloadContentType contentType = subTab?.Value is DownloadContentType t
            ? t
            : DownloadContentType.Drama;

        switch (contentType)
        {
            case DownloadContentType.Drama:
            {
                IReadOnlyList<LocalLibraryEntry> entries =
                    await _downloadService.GetDownloadedLibraryAsync(MediaType.Drama, ct);
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (LocalLibraryEntry entry in entries)
                {
                    Drama drama = new()
                    {
                        Id = entry.Metadata.MediaId,
                        Title = entry.Metadata.Title,
                        CoverUrl = entry.CoverPath ?? string.Empty,
                        EpisodeCount =
                            entry.Metadata.TotalItemCount > 0
                                ? entry.Metadata.TotalItemCount
                                : entry.AvailableItems.Count,
                        Remark = entry.Metadata.Description,
                    };
                    Dramas.Add(
                        new DramaItemViewModel(drama)
                        {
                            LocalEntry = entry,
                            ProgressText = FormatHelper.FormatPlural(
                                entry.AvailableItems.Count,
                                Resources.DownloadedEpisodeCountSingularFormat,
                                Resources.DownloadedEpisodeCountFormat
                            ),
                        }
                    );
                }
                HasMore = false;
                break;
            }
            case DownloadContentType.VideoAlbum:
            {
                IReadOnlyList<LocalLibraryEntry> entries =
                    await _downloadService.GetDownloadedLibraryAsync(MediaType.VideoAlbum, ct);
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (LocalLibraryEntry entry in entries)
                {
                    VideoAlbum album = new()
                    {
                        Id = entry.Metadata.MediaId,
                        Title = entry.Metadata.Title,
                        CoverUrl = entry.CoverPath ?? string.Empty,
                        Description = entry.Metadata.Description,
                        Author = new User { Name = entry.Metadata.Author },
                        VideoCount =
                            entry.Metadata.TotalItemCount > 0
                                ? entry.Metadata.TotalItemCount
                                : entry.AvailableItems.Count,
                    };
                    VideoAlbums.Add(
                        new UserVideoAlbumItemViewModel(album, localEntry: entry)
                    );
                }
                HasMore = false;
                break;
            }
            case DownloadContentType.ShortVideo:
            {
                IReadOnlyList<LocalLibraryEntry> entries =
                    await _downloadService.GetDownloadedLibraryAsync(MediaType.ShortVideo, ct);
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (LocalLibraryEntry entry in entries)
                {
                    LocalItemMetadata? firstEp = entry.AvailableItems.FirstOrDefault();
                    ShortVideo sv = new()
                    {
                        Id = firstEp?.ItemId ?? entry.Metadata.MediaId,
                        Title = entry.Metadata.Title,
                        CoverUrl = entry.CoverPath ?? string.Empty,
                        Duration = firstEp is not null
                            ? TimeSpan.FromMilliseconds(firstEp.DurationMs)
                            : TimeSpan.Zero,
                        Author = new User { Name = entry.Metadata.Author },
                    };
                    ShortVideos.Add(
                        new UserShortVideoItemViewModel(
                            sv,
                            localEntry: entry,
                            badgeText: Resources.Downloaded
                        )
                    );
                }
                HasMore = false;
                break;
            }
            case DownloadContentType.Post:
            {
                IReadOnlyList<LocalLibraryEntry> entries =
                    await _downloadService.GetDownloadedLibraryAsync(MediaType.Post, ct);
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (LocalLibraryEntry entry in entries)
                {
                    Post post = new()
                    {
                        Id = entry.Metadata.MediaId,
                        Title = entry.Metadata.Title,
                        Text = entry.Metadata.Description,
                        Author = new User { Name = entry.Metadata.Author },
                        Images = string.IsNullOrEmpty(entry.CoverPath)
                            ? []
                            : [new PostImage { Url = entry.CoverPath }],
                    };
                    Posts.Add(new UserPostItemViewModel(post, localEntry: entry));
                }
                HasMore = false;
                break;
            }
            case DownloadContentType.Novel:
            {
                IReadOnlyList<LocalLibraryEntry> entries =
                    await _downloadService.GetDownloadedLibraryAsync(MediaType.Novel, ct);
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (LocalLibraryEntry entry in entries)
                {
                    Novel novel = new()
                    {
                        Id = entry.Metadata.MediaId,
                        Title = entry.Metadata.Title,
                        CoverUrl = entry.CoverPath ?? string.Empty,
                        Description = entry.Metadata.Description,
                        Author = new User { Name = entry.Metadata.Author },
                        ChapterCount =
                            entry.Metadata.TotalItemCount > 0
                                ? entry.Metadata.TotalItemCount
                                : entry.AvailableItems.Count,
                    };
                    Books.Add(new UserBookItemViewModel(novel, hideScore: true, localEntry: entry));
                }
                HasMore = false;
                break;
            }
            case DownloadContentType.Comic:
            {
                IReadOnlyList<LocalLibraryEntry> entries =
                    await _downloadService.GetDownloadedLibraryAsync(MediaType.Comic, ct);
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (LocalLibraryEntry entry in entries)
                {
                    Comic comic = new()
                    {
                        Id = entry.Metadata.MediaId,
                        Title = entry.Metadata.Title,
                        CoverUrl = entry.CoverPath ?? string.Empty,
                        Description = entry.Metadata.Description,
                        Author = new User { Name = entry.Metadata.Author },
                        ChapterCount =
                            entry.Metadata.TotalItemCount > 0
                                ? entry.Metadata.TotalItemCount
                                : entry.AvailableItems.Count,
                    };
                    Books.Add(new UserBookItemViewModel(comic, hideScore: true, localEntry: entry));
                }
                HasMore = false;
                break;
            }
            case DownloadContentType.Audiobook:
            {
                IReadOnlyList<LocalLibraryEntry> entries =
                    await _downloadService.GetDownloadedLibraryAsync(MediaType.Audiobook, ct);
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (LocalLibraryEntry entry in entries)
                {
                    Audiobook ab = new()
                    {
                        Id = entry.Metadata.MediaId,
                        Title = entry.Metadata.Title,
                        CoverUrl = entry.CoverPath ?? string.Empty,
                        Description = entry.Metadata.Description,
                        Author = new User { Name = entry.Metadata.Author },
                        ChapterCount =
                            entry.Metadata.TotalItemCount > 0
                                ? entry.Metadata.TotalItemCount
                                : entry.AvailableItems.Count,
                    };
                    Audiobooks.Add(
                        new UserAudiobookItemViewModel(ab, hideScore: true, localEntry: entry)
                    );
                }
                HasMore = false;
                break;
            }
        }
    }

    private static Audiobook ResolveLocalAudiobookDisplay(
        Audiobook target,
        LocalLibraryEntry? localEntry
    )
    {
        if (localEntry is null)
        {
            return target;
        }

        return new Audiobook
        {
            Id = !string.IsNullOrWhiteSpace(target.Id) ? target.Id : localEntry.Metadata.MediaId,
            Title = !string.IsNullOrWhiteSpace(target.Title)
                ? target.Title
                : localEntry.Metadata.Title,
            CoverUrl = !string.IsNullOrWhiteSpace(target.CoverUrl)
                ? target.CoverUrl
                : (localEntry.CoverPath ?? string.Empty),
            Description = !string.IsNullOrWhiteSpace(target.Description)
                ? target.Description
                : localEntry.Metadata.Description,
            Author = !string.IsNullOrWhiteSpace(target.Author.Name)
                ? target.Author
                : new User { Name = localEntry.Metadata.Author },
            ChapterCount =
                target.ChapterCount > 0
                    ? target.ChapterCount
                    : (
                        localEntry.Metadata.TotalItemCount > 0
                            ? localEntry.Metadata.TotalItemCount
                            : localEntry.AvailableItems.Count
                    ),
        };
    }

    private static Comic ResolveLocalComicDisplay(Comic target, LocalLibraryEntry? localEntry)
    {
        if (localEntry is null)
        {
            return target;
        }

        return new Comic
        {
            Id = !string.IsNullOrWhiteSpace(target.Id) ? target.Id : localEntry.Metadata.MediaId,
            Title = !string.IsNullOrWhiteSpace(target.Title)
                ? target.Title
                : localEntry.Metadata.Title,
            ShortTitle = target.ShortTitle,
            CoverUrl = !string.IsNullOrWhiteSpace(target.CoverUrl)
                ? target.CoverUrl
                : (localEntry.CoverPath ?? string.Empty),
            Description = !string.IsNullOrWhiteSpace(target.Description)
                ? target.Description
                : localEntry.Metadata.Description,
            Author = !string.IsNullOrWhiteSpace(target.Author.Name)
                ? target.Author
                : new User { Name = localEntry.Metadata.Author },
            Category = target.Category,
            Status = target.Status,
            StatusText = target.StatusText,
            Score = target.Score,
            ActiveReaderCount = target.ActiveReaderCount,
            TotalReadCount = target.TotalReadCount,
            FavoriteCount = target.FavoriteCount,
            WordCount = target.WordCount,
            ChapterCount =
                target.ChapterCount > 0
                    ? target.ChapterCount
                    : (
                        localEntry.Metadata.TotalItemCount > 0
                            ? localEntry.Metadata.TotalItemCount
                            : localEntry.AvailableItems.Count
                    ),
            Tags = target.Tags,
        };
    }

    private static Novel ResolveLocalNovelDisplay(Novel target, LocalLibraryEntry? localEntry)
    {
        if (localEntry is null)
        {
            return target;
        }

        return new Novel
        {
            Id = !string.IsNullOrWhiteSpace(target.Id) ? target.Id : localEntry.Metadata.MediaId,
            Title = !string.IsNullOrWhiteSpace(target.Title)
                ? target.Title
                : localEntry.Metadata.Title,
            ShortTitle = target.ShortTitle,
            CoverUrl = !string.IsNullOrWhiteSpace(target.CoverUrl)
                ? target.CoverUrl
                : (localEntry.CoverPath ?? string.Empty),
            Description = !string.IsNullOrWhiteSpace(target.Description)
                ? target.Description
                : localEntry.Metadata.Description,
            Author = !string.IsNullOrWhiteSpace(target.Author.Name)
                ? target.Author
                : new User { Name = localEntry.Metadata.Author },
            Category = target.Category,
            Status = target.Status,
            StatusText = target.StatusText,
            Score = target.Score,
            ActiveReaderCount = target.ActiveReaderCount,
            WordCount = target.WordCount,
            ChapterCount =
                target.ChapterCount > 0
                    ? target.ChapterCount
                    : (
                        localEntry.Metadata.TotalItemCount > 0
                            ? localEntry.Metadata.TotalItemCount
                            : localEntry.AvailableItems.Count
                    ),
            Tags = target.Tags,
        };
    }

    private static Drama ResolveLocalDramaDisplay(Drama target, LocalLibraryEntry? localEntry)
    {
        if (localEntry is null)
        {
            return target;
        }

        int fallbackEpisodeCount =
            localEntry.Metadata.TotalItemCount > 0
                ? localEntry.Metadata.TotalItemCount
                : localEntry.AvailableItems.Count;

        return new Drama
        {
            Id = target.Id,
            Title = !string.IsNullOrWhiteSpace(target.Title)
                ? target.Title
                : localEntry.Metadata.Title,
            CoverUrl = !string.IsNullOrWhiteSpace(localEntry.CoverPath)
                ? localEntry.CoverPath
                : target.CoverUrl,
            EpisodeCount = target.EpisodeCount > 0 ? target.EpisodeCount : fallbackEpisodeCount,
            Status = target.Status,
            Category = target.Category,
            Score = target.Score,
            PlayCount = target.PlayCount,
            OnlineDate = target.OnlineDate,
            Remark = !string.IsNullOrWhiteSpace(target.Remark)
                ? target.Remark
                : localEntry.Metadata.Description,
            TrailerVideoIds = target.TrailerVideoIds,
        };
    }
}
