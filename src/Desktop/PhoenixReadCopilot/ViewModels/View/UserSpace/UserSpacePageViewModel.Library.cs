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
        HistoryContentType contentType = subTab?.Value is HistoryContentType t
            ? t
            : HistoryContentType.Drama;

        switch (contentType)
        {
            case HistoryContentType.Drama:
            {
                HistoryPage<Drama> page = await _historyService.GetDramaHistoryAsync(
                    30,
                    _offset,
                    ct
                );
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                IReadOnlyList<LocalLibraryEntry> localEntries =
                    await _downloadService.GetDownloadedLibraryAsync(MediaType.Drama, ct);
                Dictionary<string, LocalLibraryEntry> localMap = localEntries.ToDictionary(
                    e => e.Metadata.MediaId,
                    StringComparer.Ordinal
                );

                foreach (HistoryItem<Drama> item in page.Items)
                {
                    bool hasLocalMatch = localMap.TryGetValue(
                        item.Target.Id,
                        out LocalLibraryEntry? localEntry
                    );
                    bool isLocalPath =
                        !string.IsNullOrWhiteSpace(item.Target.CoverUrl)
                        && Path.IsPathRooted(item.Target.CoverUrl);
                    string? progressText = HistoryProgressFormatter.FormatEpisode(
                        item.EpisodeNumber,
                        item.Target.EpisodeCount
                    );

                    Videos.Add(
                        new DramaItemViewModel(item.Target)
                        {
                            LocalEntry = hasLocalMatch ? localEntry : null,
                            IsLocalOverride = hasLocalMatch || isLocalPath,
                            InitialEpisodeId = string.IsNullOrEmpty(item.VideoId)
                                ? null
                                : item.VideoId,
                            InitialPositionMs =
                                item.CurrentPositionMs > 0 ? item.CurrentPositionMs : null,
                            ProgressText = progressText,
                        }
                    );
                }

                _offset = page.NextOffset;
                HasMore = page.HasMore;
                break;
            }
            case HistoryContentType.VideoAlbum:
            {
                HistoryPage<VideoAlbum> page = await _historyService.GetVideoAlbumHistoryAsync(
                    30,
                    _offset,
                    ct
                );
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                IReadOnlyList<LocalLibraryEntry> localEntries =
                    await _downloadService.GetDownloadedLibraryAsync(MediaType.VideoAlbum, ct);
                Dictionary<string, LocalLibraryEntry> localMap = localEntries.ToDictionary(
                    e => e.Metadata.MediaId,
                    StringComparer.Ordinal
                );

                foreach (HistoryItem<VideoAlbum> item in page.Items)
                {
                    localMap.TryGetValue(item.Target.Id, out LocalLibraryEntry? localEntry);
                    VideoAlbums.Add(
                        new UserVideoAlbumItemViewModel(
                            item.Target,
                            item.VideoId,
                            item.CurrentPositionMs > 0 ? item.CurrentPositionMs : null,
                            item.EpisodeNumber,
                            localEntry
                        )
                    );
                }

                _offset = page.NextOffset;
                HasMore = page.HasMore;
                break;
            }
            case HistoryContentType.ShortVideo:
            {
                HistoryPage<ShortVideo> page = await _historyService.GetShortVideoHistoryAsync(
                    30,
                    _offset,
                    ct
                );
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                IReadOnlyList<LocalLibraryEntry> localEntries =
                    await _downloadService.GetDownloadedLibraryAsync(MediaType.ShortVideo, ct);
                Dictionary<string, LocalLibraryEntry> localMap = localEntries.ToDictionary(
                    e => e.Metadata.MediaId,
                    StringComparer.Ordinal
                );

                foreach (HistoryItem<ShortVideo> item in page.Items)
                {
                    string svId = !string.IsNullOrEmpty(item.Target.VideoId)
                        ? item.Target.VideoId
                        : item.Target.Id;
                    localMap.TryGetValue(svId, out LocalLibraryEntry? localEntry);
                    ShortVideos.Add(
                        new UserShortVideoItemViewModel(
                            item.Target,
                            item.CurrentPositionMs > 0 ? item.CurrentPositionMs : null,
                            localEntry
                        )
                    );
                }

                _offset = page.NextOffset;
                HasMore = page.HasMore;
                break;
            }
            case HistoryContentType.Post:
            {
                HistoryPage<Post> page = await _historyService.GetPostHistoryAsync(30, _offset, ct);
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (HistoryItem<Post> item in page.Items)
                {
                    Posts.Add(new UserPostItemViewModel(item.Target));
                }

                _offset = page.NextOffset;
                HasMore = page.HasMore;
                break;
            }
            case HistoryContentType.Novel:
            {
                HistoryPage<BookHistoryItem> page = await _historyService.GetBookHistoryAsync(
                    30,
                    _offset,
                    ct
                );
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (HistoryItem<BookHistoryItem> item in page.Items)
                {
                    int? ep = item.EpisodeNumber > 0 ? item.EpisodeNumber : null;
                    if (item.Target.Value is Novel novel)
                    {
                        Books.Add(new UserBookItemViewModel(novel, ep));
                    }
                    else if (item.Target.Value is Comic comic)
                    {
                        Books.Add(new UserBookItemViewModel(comic, ep));
                    }
                }

                _offset = page.NextOffset;
                HasMore = page.HasMore;
                break;
            }
            case HistoryContentType.Audiobook:
            {
                HistoryPage<Audiobook> page = await _historyService.GetAudiobookHistoryAsync(
                    30,
                    _offset,
                    ct
                );
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (HistoryItem<Audiobook> item in page.Items)
                {
                    Audiobooks.Add(
                        new UserAudiobookItemViewModel(
                            item.Target,
                            item.EpisodeNumber > 0 ? item.EpisodeNumber : null
                        )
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
                Videos.Add(new DramaItemViewModel(item));
            }

            _offset = page.NextOffset;
            HasMore = page.HasMore;
            return;
        }

        HistoryContentType contentType = subTab?.Value is HistoryContentType t
            ? t
            : HistoryContentType.Drama;

        switch (contentType)
        {
            case HistoryContentType.Drama:
            {
                IReadOnlyList<Drama> items = await _favoriteService.GetDramaFavoritesAsync(ct);
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (Drama item in items)
                {
                    Videos.Add(new DramaItemViewModel(item));
                }

                HasMore = false;
                break;
            }
            case HistoryContentType.VideoAlbum:
            {
                IReadOnlyList<VideoAlbum> items =
                    await _favoriteService.GetVideoAlbumFavoritesAsync(ct);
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
            case HistoryContentType.ShortVideo:
            {
                IReadOnlyList<ShortVideo> items =
                    await _favoriteService.GetShortVideoFavoritesAsync(ct);
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (ShortVideo item in items)
                {
                    ShortVideos.Add(new UserShortVideoItemViewModel(item));
                }

                HasMore = false;
                break;
            }
            case HistoryContentType.Post:
            {
                PostFavoritePage page = await _favoriteService.GetPostFavoritesAsync(
                    _offset,
                    30,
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
            case HistoryContentType.Novel:
            {
                IReadOnlyList<Novel> items = await _favoriteService.GetNovelFavoritesAsync(ct);
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (Novel item in items)
                {
                    Books.Add(new UserBookItemViewModel(item));
                }

                HasMore = false;
                break;
            }
            case HistoryContentType.Audiobook:
            {
                IReadOnlyList<Audiobook> items = await _favoriteService.GetAudiobookFavoritesAsync(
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
                    Videos.Add(new DramaItemViewModel(item));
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
                    ShortVideos.Add(new UserShortVideoItemViewModel(item));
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
            case ViewLaterType.Novel:
            {
                IReadOnlyList<Novel> items = await _viewLaterService.GetItemsAsync<Novel>(type, ct);
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (Novel item in items)
                {
                    Books.Add(new UserBookItemViewModel(item));
                }
                break;
            }
            case ViewLaterType.Comic:
            {
                IReadOnlyList<Comic> items = await _viewLaterService.GetItemsAsync<Comic>(type, ct);
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (Comic item in items)
                {
                    Books.Add(new UserBookItemViewModel(item));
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
                        Videos.Add(
                            new DramaItemViewModel(drama)
                            {
                                InitialEpisodeId = string.IsNullOrEmpty(item.VideoId)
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
                        ShortVideos.Add(new UserShortVideoItemViewModel(sv));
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
                        Videos.Add(
                            new DramaItemViewModel(drama)
                            {
                                InitialEpisodeId = string.IsNullOrEmpty(item.VideoId)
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
                    ct
                );
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (ShortVideo item in items)
                {
                    ShortVideos.Add(new UserShortVideoItemViewModel(item));
                }
                HasMore = false;
                break;
            }
            case LikeType.Post:
            {
                IReadOnlyList<Post> items = await _likeService.GetLikedItemsAsync<Post>(type, ct);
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
                            entry.Metadata.TotalEpisodeCount > 0
                                ? entry.Metadata.TotalEpisodeCount
                                : entry.AvailableEpisodes.Count,
                        Remark = entry.Metadata.Description,
                    };
                    Videos.Add(
                        new DramaItemViewModel(drama)
                        {
                            LocalEntry = entry,
                            ProgressText = FormatHelper.FormatPlural(
                                entry.AvailableEpisodes.Count,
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
                        VideoCount =
                            entry.Metadata.TotalEpisodeCount > 0
                                ? entry.Metadata.TotalEpisodeCount
                                : entry.AvailableEpisodes.Count,
                    };
                    VideoAlbums.Add(
                        new UserVideoAlbumItemViewModel(
                            album,
                            episodeNumber: entry.AvailableEpisodes.Count,
                            localEntry: entry
                        )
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
                    LocalEpisodeMetadata? firstEp = entry.AvailableEpisodes.FirstOrDefault();
                    ShortVideo sv = new()
                    {
                        Id = entry.Metadata.MediaId,
                        VideoId = firstEp?.VideoId ?? entry.Metadata.MediaId,
                        Title = entry.Metadata.Title,
                        CoverUrl = entry.CoverPath ?? string.Empty,
                        DurationSeconds = firstEp is not null
                            ? (int)(firstEp.DurationMs / 1000)
                            : 0,
                        Author = new PhoenixReadApi.User { Name = entry.Metadata.Author },
                    };
                    ShortVideos.Add(new UserShortVideoItemViewModel(sv, localEntry: entry));
                }
                HasMore = false;
                break;
            }
            case DownloadContentType.Novel:
            case DownloadContentType.Comic:
            case DownloadContentType.Audiobook:
                HasMore = false;
                break;
        }
    }
}
