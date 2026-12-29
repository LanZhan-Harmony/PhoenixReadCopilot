using Microsoft.Extensions.Logging;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Reading;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 漫画本地书签、精细进度与单书设置存储实现（按用户账号隔离）.
/// </summary>
public sealed class ComicStoreService : IComicStoreService
{
    private readonly IAuthenticationService _authService;
    private readonly UserScopedJsonStore<ComicBookmark> _bookmarkStore;
    private readonly UserScopedJsonStore<ComicReadingProgress> _progressStore;
    private readonly UserScopedJsonStore<ComicBookSettingsEntry> _bookSettingsStore;

    /// <inheritdoc/>
    public event EventHandler<string>? BookmarksChanged;

    public ComicStoreService(
        IAuthenticationService authService,
        IPathService pathService,
        ILogger<ComicStoreService> logger
    )
    {
        _authService = authService;
        _bookmarkStore = new(
            authService,
            pathService,
            logger,
            "Reader",
            "comic_bookmarks.json",
            x => x.Id
        );
        _progressStore = new(authService, pathService, logger, "Reader", "comic_progress.json", x =>
            x.ComicId
        );
        _bookSettingsStore = new(
            authService,
            pathService,
            logger,
            "Reader",
            "comic_book_settings.json",
            x => x.ComicId
        );

        _authService.StateChanged += OnAuthStateChanged;
    }

    private void OnAuthStateChanged(object? sender, bool isAuthenticated)
    {
        _ = Task.WhenAll(
            _bookmarkStore.ResetAsync(),
            _progressStore.ResetAsync(),
            _bookSettingsStore.ResetAsync()
        );
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ComicBookmark>> GetBookmarksAsync(
        string comicId,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(comicId))
        {
            return [];
        }

        IReadOnlyList<ComicBookmark> all = await _bookmarkStore.GetAllAsync(cancellationToken);
        return
        [
            .. all.Where(b => string.Equals(b.ComicId, comicId, StringComparison.Ordinal))
                .OrderByDescending(b => b.CreatedAtUnixMilliseconds),
        ];
    }

    /// <inheritdoc/>
    public async Task AddBookmarkAsync(
        ComicBookmark bookmark,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(bookmark);
        if (string.IsNullOrWhiteSpace(bookmark.ComicId) || string.IsNullOrWhiteSpace(bookmark.Id))
        {
            return;
        }

        await _bookmarkStore.MutateAsync(
            (items, _) =>
            {
                items.RemoveAll(b => string.Equals(b.Id, bookmark.Id, StringComparison.Ordinal));
                items.Insert(0, bookmark);
                return true;
            },
            cancellationToken
        );
        BookmarksChanged?.Invoke(this, bookmark.ComicId);
    }

    /// <inheritdoc/>
    public async Task RemoveBookmarkAsync(
        string comicId,
        string bookmarkId,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(comicId) || string.IsNullOrWhiteSpace(bookmarkId))
        {
            return;
        }

        bool changed = await _bookmarkStore.MutateAsync(
            (items, _) =>
                items.RemoveAll(b => string.Equals(b.Id, bookmarkId, StringComparison.Ordinal)) > 0,
            cancellationToken
        );
        if (changed)
        {
            BookmarksChanged?.Invoke(this, comicId);
        }
    }

    /// <inheritdoc/>
    public async Task<ComicReadingProgress?> GetProgressAsync(
        string comicId,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(comicId))
        {
            return null;
        }

        IReadOnlyList<ComicReadingProgress> all = await _progressStore.GetAllAsync(
            cancellationToken
        );
        return all.FirstOrDefault(p => string.Equals(p.ComicId, comicId, StringComparison.Ordinal));
    }

    /// <inheritdoc/>
    public async Task SaveProgressAsync(
        ComicReadingProgress progress,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(progress);
        if (string.IsNullOrWhiteSpace(progress.ComicId))
        {
            return;
        }

        await _progressStore.MutateAsync(
            (items, _) =>
            {
                items.RemoveAll(p =>
                    string.Equals(p.ComicId, progress.ComicId, StringComparison.Ordinal)
                );
                items.Insert(0, progress);
                return true;
            },
            cancellationToken
        );
    }

    /// <inheritdoc/>
    public async Task<ComicReaderSettings?> GetBookSettingsAsync(
        string comicId,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(comicId))
        {
            return null;
        }

        IReadOnlyList<ComicBookSettingsEntry> all = await _bookSettingsStore.GetAllAsync(
            cancellationToken
        );
        return all.FirstOrDefault(e => string.Equals(e.ComicId, comicId, StringComparison.Ordinal))
            ?.Settings.Clone();
    }

    /// <inheritdoc/>
    public async Task SaveBookSettingsAsync(
        string comicId,
        ComicReaderSettings settings,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(comicId);
        ArgumentNullException.ThrowIfNull(settings);

        ComicBookSettingsEntry entry = new() { ComicId = comicId, Settings = settings.Clone() };

        await _bookSettingsStore.MutateAsync(
            (items, _) =>
            {
                items.RemoveAll(e => string.Equals(e.ComicId, comicId, StringComparison.Ordinal));
                items.Insert(0, entry);
                return true;
            },
            cancellationToken
        );
    }
}
